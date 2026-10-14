using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.Meta;

public sealed class WebhookApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private const string AppSecret = "test-secret";

    public WebhookApiTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private static string SignBody(string body)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(AppSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(body));
        return "sha256=" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    private HttpRequestMessage PostWebhook(string json, string? sigHeader = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/meta")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (sigHeader is not null)
            request.Headers.Add("X-Hub-Signature-256", sigHeader);
        else
            request.Headers.Add("X-Hub-Signature-256", SignBody(json));
        return request;
    }

    [Fact]
    public async Task VerifyWebhook_ValidToken_ShouldReturnChallenge()
    {
        var response = await _client.GetAsync(
            "/api/webhooks/meta?hub.mode=subscribe&hub.verify_token=PharmaChat2026!Verify&hub.challenge=test_challenge_123");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Be("test_challenge_123");
    }

    [Fact]
    public async Task VerifyWebhook_InvalidToken_ShouldReturn401()
    {
        var response = await _client.GetAsync(
            "/api/webhooks/meta?hub.mode=subscribe&hub.verify_token=wrong_token&hub.challenge=test");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task VerifyWebhook_MissingMode_ShouldReturn401()
    {
        var response = await _client.GetAsync(
            "/api/webhooks/meta?hub.verify_token=PharmaChat2026!Verify&hub.challenge=test");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HandleWebhook_ValidMessage_ShouldReturn200()
    {
        var json = """{"object":"page","entry":[{"id":"PAGE_123","messaging":[{"sender":{"id":"USER_789"},"recipient":{"id":"PAGE_123"},"timestamp":1700000000,"message":{"mid":"m.mid.test1","text":"Xin chao"}}]}]}""";
        var response = await _client.SendAsync(PostWebhook(json));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("received");
    }

    [Fact]
    public async Task HandleWebhook_InvalidJson_ShouldReturn400()
    {
        var json = "not json";
        var sig = SignBody(json);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/meta")
        { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hub-Signature-256", sig);
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task HandleWebhook_NonPageObject_ShouldReturn200Ignored()
    {
        var json = """{"object":"not_page","entry":[]}""";
        var response = await _client.SendAsync(PostWebhook(json));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("ignored");
    }

    [Fact]
    public async Task HandleWebhook_WithHMAC_ShouldVerifySignature()
    {
        var json = """{"object":"page","entry":[{"id":"PAGE_HMAC","messaging":[{"sender":{"id":"USER_HMAC"},"recipient":{"id":"PAGE_HMAC"},"timestamp":1700000000,"message":{"mid":"m.mid.hmac","text":"Test HMAC"}}]}]}""";
        var sig = SignBody(json);
        var response = await _client.SendAsync(PostWebhook(json, sig));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HandleWebhook_WrongHMAC_ShouldReturn401()
    {
        var json = """{"object":"page","entry":[{"id":"PAGE_BAD","messaging":[{"sender":{"id":"USER_BAD"},"recipient":{"id":"PAGE_BAD"},"timestamp":1700000000,"message":{"mid":"m.mid.bad","text":"Bad sig"}}]}]}""";
        var response = await _client.SendAsync(PostWebhook(json, "sha256=" + "0".PadLeft(64, '0')));
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HandleWebhook_NoSignature_ShouldReturn401()
    {
        var json = """{"object":"page","entry":[]}""";
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/meta")
        { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MetaAdminStatus_WithoutAuth_ShouldReturn401()
    {
        var response = await _client.GetAsync("/api/admin/meta/status");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MetaAdminStatus_WithAuth_ShouldReturnDisconnected()
    {
        var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Email = "admin@huyensongkhoe.com", Password = "admin123" });
        var loginBody = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var token = loginBody.GetProperty("accessToken").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/admin/meta/status")
        { Headers = { Authorization = new("Bearer", token) } };
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("disconnected");
    }
}
