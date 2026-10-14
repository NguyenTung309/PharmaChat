using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using FluentAssertions;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Common;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Domain.Tenants;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.Isolation;

/// <summary>
/// Conversations, KB modules/versions, and self-learning suggestions must never
/// leak across tenants.  Each fact creates a "tenant B" alongside the seeded
/// "tenant A" (a1b2c3d4...) and probes the same API with each tenant's JWT,
/// plus a few direct-DB checks.
/// </summary>
public sealed class TenantIsolationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private static readonly Guid TenantA = Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
    private static readonly Guid TenantB = Guid.Parse("b2c3d4e5-f678-901a-bcde-f23456789012");

    public TenantIsolationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // ------------------------------------------------------------------ helpers

    private static string Pbkdf2Hash(string password)
    {
        const int SaltSize = 16, HashSize = 32, Iterations = 100_000;
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        using var kdf = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        return $"v2.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(kdf.GetBytes(HashSize))}";
    }

    private async Task<string> GetTokenAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    private HttpClient ClientWithToken(string token)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    /// <summary>
    /// Deterministic InMemory DB: the name is the same every run (_dbName in the factory),
    /// but the process gets a fresh process-wide store.  Returns true when a new tenant B
    /// was actually created.
    /// </summary>
    private bool EnsureTenantB()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.Tenants.Any(t => t.Id == TenantB)) return false;

        var tenant = Tenant.Create(TenantB, "other-pharmacy", "Other Pharmacy", "free");
        db.Tenants.Add(tenant);
        db.SaveChanges();

        var adminRole = Role.Create(TenantB, "Admin", "Admin");
        var saleRole  = Role.Create(TenantB, "Sale", "Sale");
        db.Roles.AddRange(adminRole, saleRole);
        db.SaveChanges();

        // v2 hash so TenantModelCacheKeyFactory never needs the legacy SHA256 migration branch
        var user = User.Create(TenantB, "User B", "user-b@other.example.com", Pbkdf2Hash("passwordB!"));
        db.Users.Add(user);
        db.SaveChanges();

        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = adminRole.Id });
        db.SaveChanges();
        return true;
    }

    /// <summary>
    /// Creates Tenant B's token and also ensures a regression-case KB module/message/suggestion exists for it
    /// so "empty list" can be distinguished from "filtered list".
    /// </summary>
    private async Task<(Guid moduleId, Guid versionId)> SeedKbForTenantBAsync()
    {
        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");
        var clientB = ClientWithToken(tokenB);

        // Create a module unique to Tenant B
        var modResp = await clientB.PostAsJsonAsync("/api/kb/modules", new
        {
            Code = "other-only",
            Name = "Other-only module",
            Description = (string?)null,
            OwnerRole = (string?)null,
        });
        modResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var mod = await modResp.Content.ReadFromJsonAsync<JsonElement>();
        var modId = Guid.Parse(mod.GetProperty("id").GetString()!);

        var versions = await clientB.GetFromJsonAsync<JsonElement>($"/api/kb/modules/{modId}");
        var versionId = Guid.Parse(versions.GetProperty("versions")[0].GetProperty("id").GetString()!);
        return (modId, versionId);
    }

    private static async Task<Guid> SeedConversationForTenantAAsync(CustomWebApplicationFactory factory)
    {
        // Write directly via AppDbContext — easier than going through the inbound endpoint.
        // Use a short-lived scope that sets the TenantA accessor so the global filter matches.
        using var scope = factory.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<TenantAccessor>();
        accessor.Set(TenantA);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conv = Conversation.Create(TenantA, "messenger", $"isolation-{Guid.NewGuid()}");
        var token = Pbkdf2Hash("irrelevant");
        db.Conversations.Add(conv);
        // Give it at least one message so the suggestion worker sees it
        db.Messages.Add(Message.Create(conv.Id, TenantA, "in", "contact", "xin chao ba con"));
        await db.SaveChangesAsync();
        return conv.Id;
    }

    // ------------------------------------------------------------------ facts

    [Fact]
    public async Task Conversation_TenantB_CannotSeeTenantAList()
    {
        EnsureTenantB();
        var seedId = await SeedConversationForTenantAAsync(_factory);

        var tokenA = await GetTokenAsync("admin@huyensongkhoe.com", "admin123");
        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");

        var listA = await ClientWithToken(tokenA).GetFromJsonAsync<JsonElement>("/api/chat/conversations");
        var listB = await ClientWithToken(tokenB).GetFromJsonAsync<JsonElement>("/api/chat/conversations");

        listA.GetArrayLength().Should().BeGreaterThan(0, "Tenant A must see the seeded conversation");
        listB.EnumerateArray().Should().NotContain(e => e.GetProperty("id").GetString() == seedId.ToString());
    }

    [Fact]
    public async Task Conversation_TenantB_CannotFetchTenantAById()
    {
        EnsureTenantB();
        var seedId = await SeedConversationForTenantAAsync(_factory);
        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");
        var resp = await ClientWithToken(tokenB).GetAsync($"/api/chat/conversations/{seedId}");
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task KbModule_TenantB_CannotSeeTenantAPModules()
    {
        EnsureTenantB();
        var tokenA = await GetTokenAsync("admin@huyensongkhoe.com", "admin123");
        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");

        // Tenant A has the seed modules (san-pham etc.); Tenant B starts empty.
        var listA = await ClientWithToken(tokenA).GetFromJsonAsync<List<JsonElement>>("/api/kb/modules");
        var listB = await ClientWithToken(tokenB).GetFromJsonAsync<List<JsonElement>>("/api/kb/modules");

        listA.Select(m => m.GetProperty("code").GetString()).Should().Contain("san-pham");
        listB.Select(m => m.GetProperty("code").GetString()).Should().NotContain("san-pham");
    }

    [Fact]
    public async Task KbVersion_TenantB_CannotFetchTenantAVersion()
    {
        EnsureTenantB();
        // Grab a Tenant A version id through Tenant A's API
        var tokenA = await GetTokenAsync("admin@huyensongkhoe.com", "admin123");
        var modules = await ClientWithToken(tokenA).GetFromJsonAsync<List<JsonElement>>("/api/kb/modules");
        var anyModule = modules.First(m => m.GetProperty("code").GetString() == "san-pham");
        var moduleId = Guid.Parse(anyModule.GetProperty("id").GetString()!);
        var detailA = await ClientWithToken(tokenA).GetFromJsonAsync<JsonElement>($"/api/kb/modules/{moduleId}");
        var versionId = Guid.Parse(detailA.GetProperty("versions")[0].GetProperty("id").GetString()!);

        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");
        var resp = await ClientWithToken(tokenB).GetAsync($"/api/kb/versions/{versionId}");
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task KbSuggestion_TenantB_CannotSeeTenantAItems()
    {
        EnsureTenantB();
        // Seed a suggestion belonging to Tenant A directly in DB so ordering doesn't matter.
        Guid suggestionId;
        {
            using var scope = _factory.Services.CreateScope();
            var accessor = scope.ServiceProvider.GetRequiredService<TenantAccessor>();
            accessor.Set(TenantA);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Must avoid duplicate question check inside AnalyzeAsync — just insert directly.
            var s = KbSuggestion.Create(TenantA, "faq", $"question-{Guid.NewGuid():N}", "answer", 3);
            db.KbSuggestions.Add(s);
            await db.SaveChangesAsync();
            suggestionId = s.Id;
        }

        var tokenA = await GetTokenAsync("admin@huyensongkhoe.com", "admin123");
        var tokenB = await GetTokenAsync("user-b@other.example.com", "passwordB!");

        var listA = await ClientWithToken(tokenA).GetFromJsonAsync<List<JsonElement>>("/api/admin/suggestions");
        var listB = await ClientWithToken(tokenB).GetFromJsonAsync<List<JsonElement>>("/api/admin/suggestions");

        var stringify = (IEnumerable<JsonElement> xs) => xs.Select(e => e.GetProperty("id").GetString()).ToHashSet();
        stringify(listA).Should().Contain(suggestionId.ToString());
        stringify(listB).Should().NotContain(suggestionId.ToString());

        // And the approve/reject endpoints must refuse it too
        var resp = await ClientWithToken(tokenB)
            .PostAsync($"/api/admin/suggestions/{suggestionId}/approve", new StringContent("{}", Encoding.UTF8, "application/json"));
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DirectDb_TenantFilters_FailClosed()
    {
        EnsureTenantB();
        var seedId = await SeedConversationForTenantAAsync(_factory);

        // Explicitly clear the singleton accessor so the next DbContext sees Guid.Empty
        // (simulates a background worker / SignalR hub scope where no JWT sets it).
        {
            using var scope = _factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<TenantAccessor>().Clear();
        }

        // Open a fresh scope — DbContext picks up Guid.Empty.
        using var testScope = _factory.Services.CreateScope();
        var db = testScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var byTenant = await db.Conversations.Where(c => c.Id == seedId).ToListAsync();
        byTenant.Should().BeEmpty("Guid.Empty tenant must not see any conversation");

        // And IgnoreQueryFilters must be the only way cross-tenant lookups succeed
        // (webhook page lookup, auth login, etc.).
        var crossTenant = await db.Conversations.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == seedId);
        crossTenant.Should().NotBeNull("IgnoreQueryFilters must bypass the tenant filter");

        // Restore the preset so subsequent tests don't break.
        {
            using var restore = _factory.Services.CreateScope();
            restore.ServiceProvider.GetRequiredService<TenantAccessor>().Set(TenantA);
        }
    }
}
