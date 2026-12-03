using PharmaChat.Infrastructure.Usage;
using PharmaChat.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Compliance;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using PharmaChat.AgentService;
using PharmaChat.AgentService.Services;
using PharmaChat.Infrastructure.Rag;
using Polly;

// Load environment variables from .env file
if (Environment.GetEnvironmentVariable("PHARMACHAT_SKIP_DOTENV") != "1")
try
{
    // Search for .env in current directory and parent directories
    // (repo root .env is 2-3 levels above the project directory)
    var envPath = Path.Combine(Directory.GetCurrentDirectory(), ".env");
    if (!File.Exists(envPath))
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(envPath))
        {
            envPath = Path.Combine(dir.FullName, ".env");
            dir = dir.Parent;
        }
    }
    if (File.Exists(envPath))
    {
        Console.WriteLine($"[Agent] Loading environment from {envPath}");
        foreach (var line in File.ReadAllLines(envPath))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("#"))
                continue;
            
            var parts = trimmed.Split(new[] { '=' }, 2);
            if (parts.Length == 2)
            {
                var key = parts[0].Trim();
                var value = parts[1].Trim();
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                {
                    Environment.SetEnvironmentVariable(key, value);
                }
            }
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[Agent] Warning: Failed to load .env file: {ex.Message}");
}

AiRuntimeOptionsResolver.ApplyEnvironmentAliases();
if (Environment.GetEnvironmentVariable("Agent__ApiKey") is null && Environment.GetEnvironmentVariable("AGENT_API_KEY") is { } agentKey)
    Environment.SetEnvironmentVariable("Agent__ApiKey", agentKey);

var builder = WebApplication.CreateBuilder(args);
var runtime = AiRuntimeOptionsResolver.Resolve(builder.Configuration);
builder.Services.AddSingleton(runtime);

// gRPC with API key interceptor
builder.Services.AddGrpc(o => o.Interceptors.Add<ApiKeyInterceptor>());

// Embedding Settings
builder.Services.AddSingleton(EmbeddingOptions.FromRuntime(runtime));

// Memory Cache for embeddings
builder.Services.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 }));

// RAG - HttpClient with Polly retry for Qdrant
builder.Services.AddHttpClient("qdrant", client =>
{
    var qdrantUrl = builder.Configuration["Qdrant:Url"] ?? "http://qdrant:6333";
    client.BaseAddress = new Uri(qdrantUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
}).AddPolicyHandler(Policy.Handle<HttpRequestException>()
    .OrResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
    .WaitAndRetryAsync(retryCount: 3, sleepDurationProvider: attempt => TimeSpan.FromMilliseconds(200 * Math.Pow(2, attempt))));

// RAG - Embedding provider (cached)
builder.Services.AddSingleton(sp => new ConfiguredEmbeddingProvider(sp.GetRequiredService<AiRuntimeConfiguration>(),sp.GetRequiredService<IAiUsageRecorder>(),"agent"));
builder.Services.AddSingleton(sp => new SqlEmbeddingGenerationStore(builder.Configuration.GetConnectionString("SqlServer")!));
builder.Services.AddSingleton<IActiveKbVersionResolver>(sp => sp.GetRequiredService<SqlEmbeddingGenerationStore>());
builder.Services.AddSingleton<IEmbeddingProvider>(sp =>
    new CachedEmbeddingProvider(
        sp.GetRequiredService<ConfiguredEmbeddingProvider>(),
        sp.GetRequiredService<IMemoryCache>(),
        sp.GetRequiredService<ILogger<CachedEmbeddingProvider>>()));

// RAG - Vector store + retriever
builder.Services.AddSingleton<IAiProviderTester>(sp => sp.GetRequiredService<AiProviderTester>());
builder.Services.AddSingleton<IVectorStore, QdrantVectorStore>();
builder.Services.AddSingleton(sp => new AiProviderTester(sp.GetRequiredService<AiRuntimeConfiguration>(),sp.GetRequiredService<IEmbeddingProvider>(),
    sp.GetRequiredService<IAiUsageRecorder>(),builder.Configuration.GetConnectionString("SqlServer")!,"agent"));
builder.Services.AddSingleton<IRagRetriever, RagRetriever>();

// Contact memory from Qdrant.
builder.Services.AddSingleton<QdrantContactMemoryProvider>();
builder.Services.AddSingleton<IContactMemoryProvider>(sp => sp.GetRequiredService<QdrantContactMemoryProvider>());

builder.Services.AddSingleton<IOptions<CostTrackerOptions>>(Options.Create(CostTrackerOptions.FromRuntime(runtime)));

builder.Services.AddSingleton<SqlUsageBudget>(sp =>
{
    var options = sp.GetRequiredService<IOptions<CostTrackerOptions>>().Value;
    return new SqlUsageBudget(builder.Configuration.GetConnectionString("SqlServer")
        ?? throw new InvalidOperationException("SQL connection is required for usage budgets."), options.MonthlyCapUsd, options.TenantCaps);
});
builder.Services.AddSingleton<IUsageBudget>(sp => sp.GetRequiredService<SqlUsageBudget>());
builder.Services.AddSingleton<IAiUsageRecorder>(sp => new SqlAiUsageRecorder(
    builder.Configuration.GetConnectionString("SqlServer")!, sp.GetRequiredService<SqlUsageBudget>(),
    sp.GetRequiredService<ILogger<SqlAiUsageRecorder>>(),
    sp.GetRequiredService<IOptions<CostTrackerOptions>>().Value.AlertThreshold));

// Agent skills
builder.Services.AddSingleton<IntentClassifier>();
builder.Services.AddSingleton<ToxicityFilter>();
builder.Services.AddSingleton<CostTracker>();
builder.Services.AddSingleton<ComplianceFilter>();

var llmOptions = LlmOptions.FromRuntime(runtime);
builder.Services.AddSingleton(llmOptions);

if (llmOptions.IsConfigured)
{
    builder.Services.AddOpenAIChatCompletion(
        llmOptions.Model, new OpenAI.OpenAIClient(new System.ClientModel.ApiKeyCredential(llmOptions.ApiKey),
            new OpenAI.OpenAIClientOptions
            {
                Endpoint = new Uri(llmOptions.BaseUrl),
                RetryPolicy = new System.ClientModel.Primitives.ClientRetryPolicy(0)
            }));
}

// Claude LLM client
builder.Services.AddSingleton<IClaudeChatClient>(sp => new ClaudeChatClient(
    llmOptions.IsConfigured ? sp.GetRequiredService<IChatCompletionService>() : null,
    llmOptions, sp.GetRequiredService<ILogger<ClaudeChatClient>>(), sp.GetRequiredService<IAiUsageRecorder>()));

// ChatAgent (fully-qualified: gRPC codegen also emits a PharmaChat.AgentService.ChatAgent)
builder.Services.AddSingleton<IChatAgent, PharmaChat.Agents.Core.Chat.ChatAgent>();

var app = builder.Build();

// Fail fast if the agent graph cannot be constructed (missing config/DI registration)
_ = app.Services.GetRequiredService<IChatAgent>();
if (app.Environment.EnvironmentName != "Test")
    await app.Services.GetRequiredService<SqlUsageBudget>()
        .ReconcileCurrentMonthAsync(DateOnly.FromDateTime(DateTime.UtcNow));

app.MapGrpcService<ChatAgentGrpcService>();

app.MapGet("/", () => "PharmaChat AgentService gRPC. Use a gRPC client to connect.");

app.Run();
