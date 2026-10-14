using System.Text;
using MassTransit;
using Microsoft.Extensions.Caching.Distributed;
using PharmaChat.Agents.Core.Chat;
using Polly;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Middleware;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
using Microsoft.EntityFrameworkCore.Infrastructure;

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
        Console.WriteLine($"[API] Loading environment from {envPath}");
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
    Console.WriteLine($"[API] Warning: Failed to load .env file: {ex.Message}");
}

// Map META_* env vars to ASP.NET Core configuration keys (Meta:AppId, etc.)
// Without this, appsettings.json placeholder values like __META_APP_ID__ would be
// returned literally because the env var name doesn't match the config key.
var envVarMap = new Dictionary<string, string>
{
    ["META_APP_ID"] = "Meta__AppId",
    ["META_APP_SECRET"] = "Meta__AppSecret",
    ["META_WEBHOOK_VERIFY_TOKEN"] = "Meta__WebhookVerifyToken",
    ["META_ENCRYPTION_KEY"] = "Meta__EncryptionKey",
    ["META_REDIRECT_URI"] = "Meta__RedirectUri",
    ["META_SCOPES"] = "Meta__Scopes",
    ["META_ENABLE_INSTAGRAM"] = "Meta__EnableInstagram",
    ["JWT_SIGNING_KEY"] = "Jwt__SigningKey",
    ["SA_PASSWORD"] = "ConnectionStrings__SqlServer__Password",
    ["REDIS_PASSWORD"] = "ConnectionStrings__Redis__Password",
    ["RABBITMQ_USER"] = "RabbitMQ__User",
    ["RABBITMQ_PASS"] = "RabbitMQ__Pass",
    ["OPENAI_API_KEY"] = "OpenAI__ApiKey",
    ["EMBEDDING_API_KEY"] = "Embedding__ApiKey",
    ["LLM_API_KEY"] = "AgentService__ApiKey",
    ["AGENT_API_KEY"] = "AgentService__ApiKey",
};
foreach (var (envKey, configKey) in envVarMap)
{
    var envValue = Environment.GetEnvironmentVariable(envKey);
    if (!string.IsNullOrEmpty(envValue))
    {
        Environment.SetEnvironmentVariable(configKey, envValue);
    }
}
Console.WriteLine($"[API] Meta config: AppId={(Environment.GetEnvironmentVariable("META_APP_ID") ?? "(empty)")}, AppSecret={(Environment.GetEnvironmentVariable("META_APP_SECRET") is { Length: > 0 } s ? $"set ({s.Length} chars)" : "(empty)")}");

var builder = WebApplication.CreateBuilder(args);
var isTest = builder.Environment.EnvironmentName == "Test";

// JWT — Jwt:SigningKey must be set (via env var JWT_SIGNING_KEY in Docker,
// or Jwt:SigningKey in user-secrets/ENV elsewhere). appsettings.json has a placeholder.
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));
var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
if (!isTest)
{
    var rawKey = jwtSettings.SigningKey;
    // Treat both empty and the committed placeholder as "not set"
    if (string.IsNullOrWhiteSpace(rawKey) || rawKey.StartsWith("__JWT_", StringComparison.Ordinal))
        throw new InvalidOperationException(
            "Jwt:SigningKey is not configured. Set JWT_SIGNING_KEY env var (e.g. openssl rand -base64 48) or Jwt:SigningKey in user secrets.");
    if (rawKey.Length < 32)
        throw new InvalidOperationException(
            "Jwt:SigningKey must be at least 32 characters long.");
}

// Meta — warn on missing non-critical secrets (EncryptionKey only needed when
// Meta integration is actively used; WebhookVerifyToken only for webhook registration)
var metaEncryptionKey = builder.Configuration["Meta:EncryptionKey"] ?? string.Empty;
if (!isTest && string.IsNullOrWhiteSpace(metaEncryptionKey))
{
    Console.WriteLine("[API] WARNING: Meta:EncryptionKey is not set. " +
        "Meta page-token encryption/decryption will fail until you set META_ENCRYPTION_KEY.");
}
// Log Meta webhook config status at startup for diagnostic purposes
if (!isTest)
{
    var metaAppId = builder.Configuration["Meta:AppId"] ?? "";
    var metaAppSecret = builder.Configuration["Meta:AppSecret"] ?? "";
    var metaVerifyToken = builder.Configuration["Meta:WebhookVerifyToken"] ?? "";
    var isPlaceholder = metaAppSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
    Console.WriteLine($"[API] Meta config: AppId={(!string.IsNullOrEmpty(metaAppId) ? metaAppId : "(empty)")}, " +
        $"AppSecret={(isPlaceholder ? "PLACEHOLDER — webhook HMAC will fail!" : !string.IsNullOrEmpty(metaAppSecret) ? $"set ({metaAppSecret.Length} chars)" : "(empty)")}, " +
        $"VerifyToken={(!string.IsNullOrEmpty(metaVerifyToken) ? "set" : "(empty)")}, " +
        $"EncryptionKey={(!string.IsNullOrWhiteSpace(metaEncryptionKey) ? "set" : "(empty)")}");
    if (isPlaceholder || string.IsNullOrEmpty(metaAppSecret))
        Console.WriteLine("[API] WARNING: Meta:AppSecret is not configured — ALL webhook requests from Facebook will be rejected (401)!");
}
builder.Services.AddSingleton(jwtSettings);

builder.Services.Configure<EmbeddingOptions>(builder.Configuration.GetSection(EmbeddingOptions.SectionName));
var embeddingOptions = builder.Configuration.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new EmbeddingOptions();
if (string.IsNullOrWhiteSpace(embeddingOptions.BaseUrl))
    embeddingOptions.OpenAiBaseUrlFallback = builder.Configuration["OpenAI:BaseUrl"];
builder.Services.AddSingleton(embeddingOptions);

// Database
if (isTest)
    builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase($"PharmaChatTest_{Guid.NewGuid()}"));
else
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServer"), b => b.MigrationsAssembly("PharmaChat.Api").EnableRetryOnFailure(5, TimeSpan.FromSeconds(3), null)));

builder.Services.AddSignalR();

if (isTest) { builder.Services.AddDistributedMemoryCache(); builder.Services.AddMemoryCache(); }
else { builder.Services.AddStackExchangeRedisCache(o => { o.Configuration = builder.Configuration.GetConnectionString("Redis"); o.InstanceName = "pharmachat_"; }); }

builder.Services.AddScoped<TenantAccessor>();
builder.Services.AddScoped<ITenantAccessor>(sp => sp.GetRequiredService<TenantAccessor>());
builder.Services.AddSingleton<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();

builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<ITenantRepository, TenantRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IKbModuleRepository, KbModuleRepository>();

builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<KbService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<MetaService>();
builder.Services.AddScoped<SeedDataService>();
builder.Services.AddSingleton<AgentGrpcClient>();
builder.Services.AddScoped<SelfLearningService>();
builder.Services.AddScoped<OutboundPublisher>();
builder.Services.Configure<CostTrackerOptions>(builder.Configuration.GetSection(CostTrackerOptions.SectionName));
builder.Services.AddSingleton<CostTracker>();
// TODO: MassTransit v8+ requires license — re-enable when license key is configured
// builder.Services.AddHostedService<SelfLearningWorker>();

// Message queue — RabbitMQ + MassTransit (InMemory in Test)
// TODO: MassTransit v8+ requires license — re-enable when license key is configured
/*
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OutboundConsumer>();
    if (isTest)
    {
        x.UsingInMemory((context, cfg) =>
        {
            cfg.UseMessageRetry(r => r.Exponential(3, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2)));
            cfg.ConfigureEndpoints(context);
        });
    }
    else
    {
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(builder.Configuration["RabbitMQ:Host"] ?? "localhost", "/", h =>
            {
                h.Username(builder.Configuration["RabbitMQ:User"] ?? "guest");
                h.Password(builder.Configuration["RabbitMQ:Pass"] ?? "guest");
            });
            cfg.UseMessageRetry(r => r.Exponential(3, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2)));
            cfg.ConfigureEndpoints(context);
        });
    }
});
*/

builder.Services.AddScoped<CachedContactMemoryProvider>();
builder.Services.AddScoped<CachedConversationMeta>();

builder.Services.AddHttpClient("qdrant", c => { c.BaseAddress = new Uri(builder.Configuration["Qdrant:Url"] ?? "http://localhost:6333"); c.Timeout = TimeSpan.FromSeconds(5); })
    .AddPolicyHandler(Policy.Handle<HttpRequestException>().OrResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode).WaitAndRetryAsync(3, a => TimeSpan.FromMilliseconds(200 * Math.Pow(2, a))));

builder.Services.AddHttpClient("openai", c => { c.BaseAddress = new Uri(builder.Configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1"); c.DefaultRequestHeaders.Add("Authorization", "Bearer " + (builder.Configuration["OpenAI:ApiKey"] ?? "")); c.Timeout = TimeSpan.FromSeconds(30); });
builder.Services.AddHttpClient("meta", c => { c.BaseAddress = new Uri("https://graph.facebook.com/v19.0/"); c.Timeout = TimeSpan.FromSeconds(30); });

builder.Services.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 }));
builder.Services.AddSingleton<OpenAiEmbeddingProvider>();
builder.Services.AddSingleton<IEmbeddingProvider>(sp => new CachedEmbeddingProvider(sp.GetRequiredService<OpenAiEmbeddingProvider>(), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<ILogger<CachedEmbeddingProvider>>()));
builder.Services.AddSingleton<IVectorStore, QdrantVectorStore>();
builder.Services.AddSingleton<IRagRetriever, RagRetriever>();
builder.Services.AddSingleton<KbDeployService>();
builder.Services.AddSingleton<QdrantContactMemoryProvider>();
builder.Services.AddSingleton<IContactMemoryProvider>(sp => new CachedContactMemoryProvider(sp.GetRequiredService<QdrantContactMemoryProvider>(), sp.GetRequiredService<IDistributedCache>(), sp.GetRequiredService<ILogger<CachedContactMemoryProvider>>()));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => { o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true, ValidIssuer = jwtSettings.Issuer, ValidAudience = jwtSettings.Audience, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey)), ClockSkew = TimeSpan.FromSeconds(15) }; });
builder.Services.AddAuthorization(o => o.AddPolicy("admin", p => p.RequireRole("Admin")));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => o.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "PharmaChat API", Version = "v1" }));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:3000", "http://localhost:3001", "http://localhost:3002").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

if (!isTest)
{
    for (int attempt = 0; attempt < 10; attempt++)
    {
        try
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await DatabaseMigrationRunner.MigrateAsync(db);
            var seeder = scope.ServiceProvider.GetRequiredService<SeedDataService>();
            await seeder.SeedAsync();
            Console.WriteLine("[API] DB seeded.");
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[API] Seed attempt {attempt + 1} failed: {ex.Message}");
            if (attempt < 9) await Task.Delay(3000);
        }
    }
}

// Ensure Qdrant collections exist
if (!isTest)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var vectorStore = scope.ServiceProvider.GetRequiredService<IVectorStore>();
        var embedder = scope.ServiceProvider.GetRequiredService<IEmbeddingProvider>();
        await vectorStore.EnsureCollectionAsync("kb_versions", embedder.Dimension);
        await vectorStore.EnsureCollectionAsync("contact_memories", embedder.Dimension);
        Console.WriteLine("[API] Qdrant collections ensured.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[API] Qdrant collection ensure failed: {ex.Message}");
    }
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment() || app.Environment.EnvironmentName == "Test")
{
    app.UseSwagger();
    app.UseSwaggerUI(o => { o.SwaggerEndpoint("/swagger/v1/swagger.json", "PharmaChat API v1"); o.RoutePrefix = "swagger"; });
}
app.UseMiddleware<TenantMiddleware>();
app.MapAuth();
app.MapKb();
app.MapChat();
app.MapMeta();
app.MapSelfLearning();
app.MapCost();
app.MapHub<ChatHub>("/hubs/chat");
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

Console.WriteLine("[API] Listening on http://localhost:5000");
app.Run();