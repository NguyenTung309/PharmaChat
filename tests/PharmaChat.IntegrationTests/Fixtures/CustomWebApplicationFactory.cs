using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Auth;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Domain.Tenants;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
using System.Security.Cryptography;
using System.Text;

namespace PharmaChat.IntegrationTests.Fixtures;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly Guid SeedTenantId = Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
    private readonly string _dbName = $"PharmaChatTest_{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            var inMemory = new Dictionary<string, string?>
            {
                ["Meta:AppSecret"] = "test-secret",
                ["Meta:WebhookVerifyToken"] = "PharmaChat2026!Verify"
            };
            config.Sources.Add(new Microsoft.Extensions.Configuration.Memory.MemoryConfigurationSource
            {
                InitialData = inMemory!
            });
        });

        builder.ConfigureServices(services =>
        {
            // 1. Pre-set TenantAccessor
            services.RemoveAll<TenantAccessor>();
            services.AddSingleton(sp =>
            {
                var accessor = new TenantAccessor();
                accessor.Set(SeedTenantId);
                return accessor;
            });
            services.RemoveAll<ITenantAccessor>();
            services.AddScoped<ITenantAccessor>(sp => sp.GetRequiredService<TenantAccessor>());

            // 2. Replace EF with InMemory (unique per factory instance)
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));

            // 3. Replace Redis with in-memory
            services.RemoveAll<Microsoft.Extensions.Caching.Distributed.IDistributedCache>();
            services.AddDistributedMemoryCache();

            // 4. Replace MemoryCache
            services.RemoveAll<IMemoryCache>();
            services.AddMemoryCache();

            // 5. Pre-configure EmbeddingOptions so OpenAiEmbeddingProvider ctor does not throw
            //    (default ApiKey is a placeholder; use a test key and let the client be created harmlessly).
            services.RemoveAll<EmbeddingOptions>();
            services.AddSingleton(new EmbeddingOptions { ApiKey = "test-key", Model = "text-embedding-3-large", Dimension = 3072 });

            // Replace IEmbeddingProvider + IVectorStore with fakes that never call OpenAI/Qdrant
            services.RemoveAll<IEmbeddingProvider>();
            var fakeEmbedder = Substitute.For<IEmbeddingProvider>();
            fakeEmbedder.Dimension.Returns(3072);
            fakeEmbedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new float[3072]);
            services.AddSingleton(fakeEmbedder);

            services.RemoveAll<IVectorStore>();
            var fakeStore = Substitute.For<IVectorStore>();
            fakeStore.EnsureCollectionAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            fakeStore.UpsertAsync(Arg.Any<string>(), Arg.Any<IEnumerable<VectorRecord>>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            fakeStore.SearchAsync(Arg.Any<string>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<int>(), Arg.Any<IReadOnlyList<VectorMetadataFilter>?>(), Arg.Any<CancellationToken>()).Returns(new List<VectorMatch>());
            fakeStore.DeleteAsync(Arg.Any<string>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            fakeStore.DeleteByFilterAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<VectorMetadataFilter>>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            services.AddSingleton(fakeStore);

            services.RemoveAll<KbDeployService>();
            services.AddSingleton(sp => new KbDeployService(
                sp.GetRequiredService<IEmbeddingProvider>(),
                sp.GetRequiredService<IVectorStore>(),
                sp.GetRequiredService<ILogger<KbDeployService>>()));

            // 6. Seed data via hosted service
            services.AddHostedService<SeedOnStartup>();
        });
    }

    private sealed class SeedOnStartup : IHostedService
    {
        private readonly IServiceProvider _sp;
        public SeedOnStartup(IServiceProvider sp) => _sp = sp;

        public async Task StartAsync(CancellationToken ct)
        {
            using var scope = _sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureCreatedAsync(ct);

            if (await db.Tenants.AnyAsync(ct))
                return;

            var tenant = Tenant.Create(SeedTenantId, "huyen-song-khoe", "Huyen Song Khoe", "pro");
            db.Tenants.Add(tenant);

            var adminRole = Role.Create(tenant.Id, "Admin", "Admin");
            var saleRole = Role.Create(tenant.Id, "Sale", "Sale");
            db.Roles.Add(adminRole);
            db.Roles.Add(saleRole);
            await db.SaveChangesAsync(ct);

            var adminHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("admin123")));
            var adminUser = User.Create(tenant.Id, "Admin", "admin@huyensongkhoe.com", adminHash);
            db.Users.Add(adminUser);
            await db.SaveChangesAsync(ct);

            db.UserRoles.Add(new UserRole { UserId = adminUser.Id, RoleId = adminRole.Id });
            await db.SaveChangesAsync(ct);

            // KB modules
            var modules = new[]
            {
                KbModule.Create(tenant.Id, "san-pham", "San pham", "San pham"),
                KbModule.Create(tenant.Id, "faq", "FAQ", "FAQ"),
                KbModule.Create(tenant.Id, "chinh-sach", "Chinh sach", "Chinh sach"),
                KbModule.Create(tenant.Id, "compliance", "Compliance", "Compliance"),
                KbModule.Create(tenant.Id, "chat-history", "Chat History", "Chat History"),
            };
            db.KbModules.AddRange(modules);
            await db.SaveChangesAsync(ct);

            var sp = modules.First(m => m.Code == "san-pham");
            var v1 = KbVersion.Create(sp.Id, 1, "San pham content", adminUser.Id);
            v1.Deploy();
            db.KbVersions.Add(v1);
            await db.SaveChangesAsync(ct);
        }

        public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
    }
}