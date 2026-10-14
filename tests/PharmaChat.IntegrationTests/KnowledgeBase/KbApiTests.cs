using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using PharmaChat.Api.Endpoints;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.KnowledgeBase;

public sealed class KbApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly string _token;

    public KbApiTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _token = LoginAsync().GetAwaiter().GetResult();
    }

    private async Task<string> LoginAsync()
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login", new { Email = "admin@huyensongkhoe.com", Password = "admin123" });
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    private HttpRequestMessage AuthGet(string url) =>
        new(HttpMethod.Get, url) { Headers = { Authorization = new("Bearer", _token) } };

    private HttpRequestMessage AuthPost(string url, object content) =>
        new(HttpMethod.Post, url) { Headers = { Authorization = new("Bearer", _token) }, Content = JsonContent.Create(content) };

    private HttpRequestMessage AuthPut(string url, object content) =>
        new(HttpMethod.Put, url) { Headers = { Authorization = new("Bearer", _token) }, Content = JsonContent.Create(content) };

    private HttpRequestMessage AuthDelete(string url) =>
        new(HttpMethod.Delete, url) { Headers = { Authorization = new("Bearer", _token) } };

    private async Task<(Guid moduleId, Guid versionId)> CreateModuleAndGetVersionAsync(string? code = null)
    {
        code ??= $"KB-{Guid.NewGuid():N}";
        var req = new CreateModuleRequest(code, "Test Module", null, null);
        var resp = await _client.SendAsync(AuthPost("/api/kb/modules", req));
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var moduleId = body.GetProperty("id").GetGuid();
        var versionCount = body.GetProperty("versionCount").GetInt32();
        // Fetch detail to get version ID
        var detailResp = await _client.SendAsync(AuthGet($"/api/kb/modules/{moduleId}"));
        var detailBody = await detailResp.Content.ReadFromJsonAsync<JsonElement>();
        var versionId = detailBody.GetProperty("versions")[0].GetProperty("id").GetGuid();
        return (moduleId, versionId);
    }

    [Fact]
    public async Task GetModules_ShouldReturnSeededModules()
    {
        var response = await _client.SendAsync(AuthGet("/api/kb/modules"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task CreateModule_ShouldReturn201()
    {
        var code = $"TEST-{Guid.NewGuid():N}";
        var req = new CreateModuleRequest(code, "Test Module", "Integration test module", null);
        var response = await _client.SendAsync(AuthPost("/api/kb/modules", req));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().StartWith("TEST-");
        body.GetProperty("name").GetString().Should().Be("Test Module");
    }

    [Fact]
    public async Task CreateModule_DuplicateCode_ShouldReturn400()
    {
        var code = $"DUP-{Guid.NewGuid():N}";
        var req1 = new CreateModuleRequest(code, "First", null, null);
        await _client.SendAsync(AuthPost("/api/kb/modules", req1));
        var req2 = new CreateModuleRequest(code, "Second", null, null);
        var response = await _client.SendAsync(AuthPost("/api/kb/modules", req2));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetModuleDetail_ShouldReturnVersions()
    {
        var (moduleId, _) = await CreateModuleAndGetVersionAsync();
        var response = await _client.SendAsync(AuthGet($"/api/kb/modules/{moduleId}"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("versions").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetModuleDetail_NonExistent_ShouldReturn404()
    {
        var response = await _client.SendAsync(AuthGet($"/api/kb/modules/{Guid.NewGuid()}"));
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateVersion_ShouldIncrementVersionNumber()
    {
        var (moduleId, _) = await CreateModuleAndGetVersionAsync($"VER-{Guid.NewGuid():N}");
        var response = await _client.SendAsync(AuthPost($"/api/kb/modules/{moduleId}/versions", new { }));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("version").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task UpdateVersionContent_ShouldSucceed()
    {
        var (_, versionId) = await CreateModuleAndGetVersionAsync($"UPD-{Guid.NewGuid():N}");
        var response = await _client.SendAsync(AuthPut($"/api/kb/versions/{versionId}", new CreateVersionRequest("# Test Content")));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeployVersion_ShouldSucceed_WhenHasContent()
    {
        var (_, versionId) = await CreateModuleAndGetVersionAsync($"DEPLOY-{Guid.NewGuid():N}");
        await _client.SendAsync(AuthPut($"/api/kb/versions/{versionId}", new CreateVersionRequest("Content for deployment")));
        var response = await _client.SendAsync(AuthPost($"/api/kb/versions/{versionId}/deploy", new { }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("deployed");
    }

    [Fact]
    public async Task DeployVersion_EmptyContent_ShouldReturn400()
    {
        var (_, versionId) = await CreateModuleAndGetVersionAsync($"EMPTY-{Guid.NewGuid():N}");
        var response = await _client.SendAsync(AuthPost($"/api/kb/versions/{versionId}/deploy", new { }));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RollbackVersion_ShouldRevertToPrevious()
    {
        var (moduleId, v1Id) = await CreateModuleAndGetVersionAsync($"ROLL-{Guid.NewGuid():N}");
        await _client.SendAsync(AuthPut($"/api/kb/versions/{v1Id}", new CreateVersionRequest("v1 content")));
        await _client.SendAsync(AuthPost($"/api/kb/versions/{v1Id}/deploy", new { }));
        var v2Resp = await _client.SendAsync(AuthPost($"/api/kb/modules/{moduleId}/versions", new { }));
        var v2Body = await v2Resp.Content.ReadFromJsonAsync<JsonElement>();
        var v2Id = v2Body.GetProperty("id").GetGuid();
        await _client.SendAsync(AuthPut($"/api/kb/versions/{v2Id}", new CreateVersionRequest("v2 content")));
        await _client.SendAsync(AuthPost($"/api/kb/versions/{v2Id}/deploy", new { }));
        var response = await _client.SendAsync(AuthPost($"/api/kb/versions/{v2Id}/rollback", new { }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("deployed");
    }

    [Fact]
    public async Task DeleteModule_ShouldArchive()
    {
        var (moduleId, _) = await CreateModuleAndGetVersionAsync($"DEL-{Guid.NewGuid():N}");
        var response = await _client.SendAsync(AuthDelete($"/api/kb/modules/{moduleId}"));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task KbEndpoints_WithoutAuth_ShouldReturn401()
    {
        var response = await _client.GetAsync("/api/kb/modules");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}