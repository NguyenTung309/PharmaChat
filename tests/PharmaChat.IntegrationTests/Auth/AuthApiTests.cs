using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.Auth;

public sealed class AuthApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthApiTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Login_WithSeededAdmin_ShouldReturnToken()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("refreshToken").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("user").GetProperty("email").GetString().Should().Be("admin@huyensongkhoe.com");
        body.GetProperty("user").GetProperty("role").GetString().Should().Be("Admin");
    }

    [Fact]
    public async Task Login_WithWrongPassword_ShouldReturn400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "wrongpassword"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("error").GetString().Should().Contain("khong dung");
    }

    [Fact]
    public async Task Login_WithNonexistentEmail_ShouldReturn400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "nobody@example.com",
            Password = "anything"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<string> GetAdminTokenAsync()
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    private HttpRequestMessage AdminPost(string url, object content) =>
        new(HttpMethod.Post, url)
        {
            Headers = { Authorization = new("Bearer", GetAdminTokenAsync().GetAwaiter().GetResult()) },
            Content = JsonContent.Create(content)
        };

    [Fact]
    public async Task Register_WithoutAuth_ShouldReturn401()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = "test@example.com",
            Password = "Test1234!",
            DisplayName = "Test User",
            TenantSlug = "huyen-song-khoe"
        });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_ShouldCreateNewUser()
    {
        var response = await _client.SendAsync(AdminPost("/api/auth/register", new
        {
            Email = $"testuser_{Guid.NewGuid():N}@example.com",
            Password = "Test1234!",
            DisplayName = "Test User",
            TenantSlug = "huyen-song-khoe"
        }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("thanh cong");
    }

    [Fact]
    public async Task Register_DuplicateEmail_ShouldReturn400()
    {
        var email = $"dup_{Guid.NewGuid():N}@example.com";
        await _client.SendAsync(AdminPost("/api/auth/register", new
        {
            Email = email,
            Password = "Test1234!",
            DisplayName = "Dup User",
            TenantSlug = "huyen-song-khoe"
        }));

        var response = await _client.SendAsync(AdminPost("/api/auth/register", new
        {
            Email = email,
            Password = "Test1234!",
            DisplayName = "Dup User 2",
            TenantSlug = "huyen-song-khoe"
        }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RefreshToken_ShouldReturnNewTokens()
    {
        // Login first
        var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });
        var loginBody = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = loginBody.GetProperty("refreshToken").GetString()!;

        // Refresh
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = refreshToken
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("refreshToken").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task RefreshToken_InvalidToken_ShouldReturn400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = "invalid-token-12345"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetMe_WithValidToken_ShouldReturnUserInfo()
    {
        var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });
        var loginBody = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginBody.GetProperty("accessToken").GetString()!;

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("email").GetString().Should().Be("admin@huyensongkhoe.com");
    }

    [Fact]
    public async Task GetMe_WithoutToken_ShouldReturn401()
    {
        var response = await _client.GetAsync("/api/auth/me");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_ShouldRevokeRefreshToken()
    {
        var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "admin@huyensongkhoe.com",
            Password = "admin123"
        });
        var loginBody = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginBody.GetProperty("accessToken").GetString()!;
        var refreshToken = loginBody.GetProperty("refreshToken").GetString()!;

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new { RefreshToken = refreshToken });
        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // Refresh with revoked token should fail
        var refreshResp = await _client.PostAsJsonAsync("/api/auth/refresh", new
        {
            RefreshToken = refreshToken
        });
        refreshResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}