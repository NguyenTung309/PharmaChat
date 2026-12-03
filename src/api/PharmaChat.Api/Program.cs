using System.Text;
using PharmaChat.Infrastructure.Usage;
using PharmaChat.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Llm;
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
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Documents;
using PharmaChat.Infrastructure.Rag;
using Microsoft.EntityFrameworkCore.Infrastructure;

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
AiRuntimeOptionsResolver.ApplyEnvironmentAliases();

var commandMode=AiDeveloperCommands.IsCommand(args);
var builder = WebApplication.CreateBuilder(commandMode ? [] : args);
var isTest = builder.Environment.EnvironmentName == "Test";
builder.Services.AddSingleton(sp => AiRuntimeOptionsResolver.Resolve(sp.GetRequiredService<IConfiguration>()));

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

builder.Services.AddSingleton(sp => EmbeddingOptions.FromRuntime(sp.GetRequiredService<AiRuntimeConfiguration>()));
builder.Services.AddSingleton(sp => LlmOptions.FromRuntime(sp.GetRequiredService<AiRuntimeConfiguration>()));

// Database
if (isTest)
    builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase($"PharmaChatTest_{Guid.NewGuid()}"));
else
    builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServer"), b => b.MigrationsAssembly("PharmaChat.Api").EnableRetryOnFailure(5, TimeSpan.FromSeconds(3), null)));

builder.Services.AddSignalR();



builder.Services.AddScoped<TenantAccessor>();
builder.Services.AddScoped<ITenantAccessor>(sp => sp.GetRequiredService<TenantAccessor>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped(sp => new AiUsageQueryService(
    sp.GetRequiredService<AppDbContext>().Database.GetConnectionString()
        ?? throw new InvalidOperationException("SQL connection is required for AI usage reports."),
    sp.GetRequiredService<IUsageBudget>(), sp.GetRequiredService<AiRuntimeConfiguration>(),
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddScoped<SqlJobStore>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddSingleton<JobWakeSignal>();
builder.Services.AddScoped<DurableMessageService>();
builder.Services.AddScoped<ConversationModeService>();
builder.Services.AddScoped<ConversationHistoryReader>();
builder.Services.AddSingleton<IChatAgent>(sp => sp.GetRequiredService<AgentGrpcClient>());
builder.Services.AddScoped<IJobHandler, AgentTurnJobHandler>();
builder.Services.AddScoped<IJobHandler, MetaSendJobHandler>();
builder.Services.AddScoped<IJobHandler, EmbeddingReindexJobHandler>();
if (!isTest) builder.Services.AddHostedService<ChatEventWorker>();
if (!isTest) builder.Services.AddHostedService<AiUsageEventWorker>();
if (!isTest) builder.Services.AddHostedService<JobWorker>();
builder.Services.AddSingleton<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();

builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<ITenantRepository, TenantRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IKbModuleRepository, KbModuleRepository>();

builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<KbService>();
builder.Services.AddScoped<KbPublishService>();
builder.Services.AddScoped<IJobHandler, KbPublishJobHandler>();
builder.Services.AddScoped<KbArtifactCleanup>();
builder.Services.AddScoped<KbVersionWriter>();
builder.Services.AddScoped<KbDocumentService>();
builder.Services.AddScoped<IJobHandler, KbIngestionJobHandler>();
builder.Services.AddSingleton(_ =>
{
    var path = Path.GetFullPath(builder.Configuration["Documents:RootPath"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "kb-originals"));
    var webroot = Path.GetFullPath(builder.Environment.WebRootPath ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot"));
    if (path.Equals(webroot, StringComparison.OrdinalIgnoreCase) || path.StartsWith(webroot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Document storage must be outside webroot.");
    return new DocumentStorage(path);
});
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<MetaService>();
builder.Services.AddScoped<SeedDataService>();
builder.Services.AddSingleton<AgentGrpcClient>();
builder.Services.AddSingleton<IAgentProviderGateway>(sp=>sp.GetRequiredService<AgentGrpcClient>());
builder.Services.AddScoped<SelfLearningService>();
builder.Services.AddScoped<OutboundPublisher>();
builder.Services.AddSingleton<IOptions<CostTrackerOptions>>(sp => Options.Create(CostTrackerOptions.FromRuntime(sp.GetRequiredService<AiRuntimeConfiguration>())));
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
builder.Services.AddSingleton<CostTracker>();
builder.Services.AddHttpClient("qdrant", c => { c.BaseAddress = new Uri(builder.Configuration["Qdrant:Url"] ?? "http://localhost:6333"); c.Timeout = TimeSpan.FromSeconds(5); })
    .AddPolicyHandler(Policy.Handle<HttpRequestException>().OrResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode).WaitAndRetryAsync(3, a => TimeSpan.FromMilliseconds(200 * Math.Pow(2, a))));

builder.Services.AddHttpClient("openai", (sp, c) =>
{
    var llm = sp.GetRequiredService<LlmOptions>();
    if (!llm.IsConfigured) throw new InvalidOperationException("LLM configuration incomplete.");
    c.BaseAddress = new Uri(llm.BaseUrl.TrimEnd('/') + "/");
    c.DefaultRequestHeaders.Authorization = new("Bearer", llm.ApiKey);
    c.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("meta", c => { c.BaseAddress = new Uri("https://graph.facebook.com/v19.0/"); c.Timeout = TimeSpan.FromSeconds(30); });

builder.Services.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 }));
builder.Services.AddSingleton(sp => new ConfiguredEmbeddingProvider(sp.GetRequiredService<AiRuntimeConfiguration>(),sp.GetRequiredService<IAiUsageRecorder>(),"api"));
builder.Services.AddSingleton(sp => new SqlEmbeddingGenerationStore(builder.Configuration.GetConnectionString("SqlServer")!));
builder.Services.AddSingleton<IActiveKbVersionResolver>(sp => sp.GetRequiredService<SqlEmbeddingGenerationStore>());
builder.Services.AddSingleton<IEmbeddingProvider>(sp => new CachedEmbeddingProvider(sp.GetRequiredService<ConfiguredEmbeddingProvider>(), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<ILogger<CachedEmbeddingProvider>>()));
builder.Services.AddSingleton<IAiProviderTester>(sp => sp.GetRequiredService<AiProviderTester>());
builder.Services.AddSingleton<IVectorStore, QdrantVectorStore>();
builder.Services.AddSingleton(sp => new AiProviderTester(sp.GetRequiredService<AiRuntimeConfiguration>(),sp.GetRequiredService<IEmbeddingProvider>(),
    sp.GetRequiredService<IAiUsageRecorder>(),builder.Configuration.GetConnectionString("SqlServer")!,"api"));
builder.Services.AddSingleton<IRagRetriever, RagRetriever>();
builder.Services.AddSingleton<KbDeployService>();
builder.Services.AddSingleton<QdrantContactMemoryProvider>();
builder.Services.AddSingleton<IContactMemoryProvider>(sp => sp.GetRequiredService<QdrantContactMemoryProvider>());

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey)),
        ClockSkew = TimeSpan.FromSeconds(15)
    };
    o.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var principal = context.Principal!;
            if (!Guid.TryParse(principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId) ||
                !Guid.TryParse(principal.FindFirst("tenant_id")?.Value, out var tenantId))
            {
                context.Fail("Invalid session");
                return;
            }
            context.HttpContext.RequestServices.GetRequiredService<TenantAccessor>().Set(tenantId);
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId);
            if (user is null || !user.IsActive ||
                (user.MustChangePassword && !principal.HasClaim("password_change_required", "true")) ||
                (user.SecurityStamp ?? string.Empty) != (principal.FindFirst("security_stamp")?.Value ?? string.Empty) ||
                !await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == tenantId && t.IsActive))
                context.Fail("Invalid session");
        },
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                context.Token = accessToken;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(o =>
{
    var staff = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().RequireRole("Admin", "Sale")
        .RequireAssertion(c => !c.User.HasClaim("password_change_required", "true")).Build();
    o.DefaultPolicy = staff;
    o.AddPolicy("staff", staff);
    o.AddPolicy("authenticated", p => p.RequireAuthenticatedUser());
    o.AddPolicy("provider-admin", p => p.RequireAuthenticatedUser().RequireRole("Admin")
        .RequireAssertion(c => !c.User.HasClaim("password_change_required", "true")));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => o.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "PharmaChat API", Version = "v1" }));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:3000", "http://localhost:3001", "http://localhost:3002").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
if(commandMode) { Environment.ExitCode=await AiDeveloperCommands.RunAsync(app.Services,args); await app.DisposeAsync(); return; }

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
            await scope.ServiceProvider.GetRequiredService<SqlUsageBudget>()
                .ReconcileCurrentMonthAsync(DateOnly.FromDateTime(DateTime.UtcNow));
            Console.WriteLine("[API] DB seeded.");
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[API] Seed attempt {attempt + 1} failed: {ex.Message}");
            if (ex is InvalidOperationException || attempt == 9) throw;
            if (attempt < 9) await Task.Delay(3000);
        }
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
app.MapAiUsage();
app.MapAiRuntime();
app.MapBankSettings();
app.MapOrders();
app.MapPaymentImages();
app.MapJobs();
app.MapNotifications();
app.MapHub<ChatHub>("/hubs/chat");
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

Console.WriteLine("[API] Listening on http://localhost:5000");
app.Run();
