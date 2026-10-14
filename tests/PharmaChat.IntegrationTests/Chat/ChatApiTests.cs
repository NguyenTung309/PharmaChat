using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.Chat;

public sealed class ChatApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly string _token;

    public ChatApiTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _token = LoginAsync().GetAwaiter().GetResult();
    }

    private async Task<string> LoginAsync()
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    private HttpRequestMessage AuthGet(string url) =>
        new(HttpMethod.Get, url)
        {
            Headers = { Authorization = new("Bearer", _token) }
        };

    private HttpRequestMessage AuthPost(string url, object content) =>
        new(HttpMethod.Post, url)
        {
            Headers = { Authorization = new("Bearer", _token) },
            Content = JsonContent.Create(content)
        };

    [Fact]
    public async Task GetConversations_WithoutAuth_ShouldReturn401()
    {
        var response = await _client.GetAsync("/api/chat/conversations");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetConversations_EmptyDb_ShouldReturnEmpty()
    {
        var response = await _client.SendAsync(AuthGet("/api/chat/conversations"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<List<object>>();
        body.Should().NotBeNull();
    }

    [Fact]
    public async Task GetConversationDetail_NonExistent_ShouldReturn404()
    {
        var response = await _client.SendAsync(AuthGet($"/api/chat/conversations/{Guid.NewGuid()}"));
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SendReply_NonExistentConversation_ShouldReturn400()
    {
        var response = await _client.SendAsync(AuthPost(
            $"/api/chat/conversations/{Guid.NewGuid()}/reply",
            new { Content = "Hello" }));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InboundMessage_ShouldCreateConversationAndReturnMessage()
    {
        var tenantId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";
        var response = await _client.SendAsync(AuthPost("/api/chat/conversations/inbound", new
        {
            TenantId = tenantId,
            Platform = "messenger",
            ExternalThreadId = $"test-thread-{Guid.NewGuid():N}",
            SenderId = $"user-{Guid.NewGuid():N}",
            Content = "Xin chao, toi muon hoi ve san pham"
        }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetProperty("id").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("conversationId").GetGuid().Should().NotBeEmpty();
    }

    [Fact]
    public async Task InboundMessage_SameThread_ShouldReuseConversation()
    {
        var threadId = $"reuse-thread-{Guid.NewGuid():N}";
        var tenantId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";

        var resp1 = await _client.SendAsync(AuthPost("/api/chat/conversations/inbound", new
        {
            TenantId = tenantId,
            Platform = "messenger",
            ExternalThreadId = threadId,
            SenderId = "user-123",
            Content = "First message"
        }));
        var body1 = await resp1.Content.ReadFromJsonAsync<JsonElement>();
        var convId1 = body1.GetProperty("conversationId").GetGuid();

        var resp2 = await _client.SendAsync(AuthPost("/api/chat/conversations/inbound", new
        {
            TenantId = tenantId,
            Platform = "messenger",
            ExternalThreadId = threadId,
            SenderId = "user-123",
            Content = "Second message"
        }));
        var body2 = await resp2.Content.ReadFromJsonAsync<JsonElement>();
        var convId2 = body2.GetProperty("conversationId").GetGuid();

        convId2.Should().Be(convId1, "same thread should reuse conversation");
    }

    [Fact]
    public async Task GetConversations_ShouldReturnConversationsAfterInbound()
    {
        var tenantId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";
        await _client.SendAsync(AuthPost("/api/chat/conversations/inbound", new
        {
            TenantId = tenantId,
            Platform = "messenger",
            ExternalThreadId = $"list-thread-{Guid.NewGuid():N}",
            SenderId = "user-list",
            Content = "Hello for list test"
        }));

        var response = await _client.SendAsync(AuthGet("/api/chat/conversations"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task HealthEndpoint_ShouldReturnHealthy()
    {
        var response = await _client.GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("healthy");
    }
}