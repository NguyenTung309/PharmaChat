
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using Microsoft.SemanticKernel;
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

// Map unified LLM_API_KEY to all configuration keys
// Use array of tuples to avoid duplicate dictionary keys
var envVarMappings = new (string EnvKey, string ConfigKey)[]
{
    ("LLM_API_KEY", "Llm__ApiKey"),
    ("LLM_BASE_URL", "Llm__BaseUrl"),
    ("LLM_MODEL", "Llm__Model"),
    ("LLM_API_KEY", "Embedding__ApiKey"),
    ("LLM_BASE_URL", "Embedding__BaseUrl"),
    ("LLM_MODEL", "Embedding__Model"),
    ("LLM_API_KEY", "Agent__ApiKey"),
};
foreach (var (envKey, configKey) in envVarMappings)
{
    var envValue = Environment.GetEnvironmentVariable(envKey);
    if (!string.IsNullOrEmpty(envValue))
    {
        Environment.SetEnvironmentVariable(configKey, envValue);
    }
}
Console.WriteLine($"[Agent] LLM config: Model={(Environment.GetEnvironmentVariable("LLM_MODEL") ?? "(empty)")}, ApiKey={(Environment.GetEnvironmentVariable("LLM_API_KEY") is { Length: > 0 } s ? $"set ({s.Length} chars)" : "(empty)")}, BaseUrl={(Environment.GetEnvironmentVariable("LLM_BASE_URL") ?? "(empty)")}");

var builder = WebApplication.CreateBuilder(args);

// gRPC with API key interceptor
builder.Services.AddGrpc(o => o.Interceptors.Add<ApiKeyInterceptor>());

// Embedding Settings
builder.Services.Configure<EmbeddingOptions>(builder.Configuration.GetSection(EmbeddingOptions.SectionName));
var embeddingOptions = builder.Configuration.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new EmbeddingOptions();
if (string.IsNullOrWhiteSpace(embeddingOptions.BaseUrl))
    embeddingOptions.OpenAiBaseUrlFallback = builder.Configuration["OpenAI:BaseUrl"];
builder.Services.AddSingleton(embeddingOptions);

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
builder.Services.AddSingleton<OpenAiEmbeddingProvider>();
builder.Services.AddSingleton<IEmbeddingProvider>(sp =>
    new CachedEmbeddingProvider(
        sp.GetRequiredService<OpenAiEmbeddingProvider>(),
        sp.GetRequiredService<IMemoryCache>(),
        sp.GetRequiredService<ILogger<CachedEmbeddingProvider>>()));

// RAG - Vector store + retriever
builder.Services.AddSingleton<IVectorStore, QdrantVectorStore>();
builder.Services.AddSingleton<IRagRetriever, RagRetriever>();

// Contact memory (direct Qdrant, no Redis cache in AgentService)
builder.Services.AddSingleton<QdrantContactMemoryProvider>();
builder.Services.AddSingleton<IContactMemoryProvider>(sp => sp.GetRequiredService<QdrantContactMemoryProvider>());

builder.Services.Configure<CostTrackerOptions>(builder.Configuration.GetSection(CostTrackerOptions.SectionName));

// IDistributedCache (Redis in prod, memory in Test)
if (builder.Environment.EnvironmentName == "Test")
    builder.Services.AddDistributedMemoryCache();
else
    builder.Services.AddStackExchangeRedisCache(o =>
    {
        o.Configuration = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379";
        o.InstanceName = "pharmachat_";
    });

// Agent skills
builder.Services.AddSingleton<IntentClassifier>();
builder.Services.AddSingleton<ToxicityFilter>();
builder.Services.AddSingleton<CostTracker>();
builder.Services.AddSingleton<ComplianceFilter>();

// LLM options (Vilao OpenAI-compatible gateway)
var llmOptions = builder.Configuration.GetSection(LlmOptions.SectionName).Get<LlmOptions>() ?? new LlmOptions();
builder.Services.AddSingleton(llmOptions);

if (string.IsNullOrWhiteSpace(llmOptions.ApiKey))
{
    throw new InvalidOperationException(
        "Llm:ApiKey is not configured. Set it in appsettings.json or the Llm__ApiKey environment variable.");
}

#pragma warning disable SKEXP0010 // custom OpenAI-compatible endpoint overload is experimental
builder.Services.AddOpenAIChatCompletion(
    modelId: llmOptions.Model,
    endpoint: new Uri(llmOptions.BaseUrl),
    apiKey: llmOptions.ApiKey);
#pragma warning restore SKEXP0010

// Claude LLM client
builder.Services.AddSingleton<IClaudeChatClient, ClaudeChatClient>();

// ChatAgent (fully-qualified: gRPC codegen also emits a PharmaChat.AgentService.ChatAgent)
builder.Services.AddSingleton<IChatAgent, PharmaChat.Agents.Core.Chat.ChatAgent>();

var app = builder.Build();

// Fail fast if the agent graph cannot be constructed (missing config/DI registration)
_ = app.Services.GetRequiredService<IChatAgent>();

app.MapGrpcService<ChatAgentGrpcService>();

// Ensure Qdrant collections exist before serving traffic
try
{
    var vectorStore = app.Services.GetRequiredService<IVectorStore>();
    var embedder = app.Services.GetRequiredService<IEmbeddingProvider>();
    await vectorStore.EnsureCollectionAsync("kb_versions", embedder.Dimension);
    await vectorStore.EnsureCollectionAsync("contact_memories", embedder.Dimension);
    Console.WriteLine("[Agent] Qdrant collections ensured.");
}
catch (Exception ex)
{
    Console.WriteLine($"[Agent] Qdrant collection ensure failed (will retry on first upsert): {ex.Message}");
}

app.MapGet("/", () => "PharmaChat AgentService gRPC. Use a gRPC client to connect.");

app.Run();
