using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using PharmaChat.IntegrationTests.Fixtures;
using Xunit;

namespace PharmaChat.IntegrationTests.Load;

public sealed class ConcurrentConversationsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly string _token;

    public ConcurrentConversationsTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task FiftyConcurrentInboundMessages_ShouldAllSucceed()
    {
        const int concurrentCount = 50;
        var tenantId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";
        var stopwatch = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, concurrentCount).Select(async i =>
        {
            var client = _client;
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat/conversations/inbound")
            {
                Headers =
                {
                    Authorization = new("Bearer", _token)
                },
                Content = JsonContent.Create(new
                {
                    TenantId = tenantId,
                    Platform = "messenger",
                    ExternalThreadId = $"load-thread-{i}",
                    SenderId = $"load-user-{i}",
                    Content = $"Load test message {i}: Toi muon hoi ve san pham {i}"
                })
            };
            return await client.SendAsync(request);
        });

        var responses = await Task.WhenAll(tasks);
        stopwatch.Stop();

        // All should succeed
        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Verify all conversations were created
        var listRequest = new HttpRequestMessage(HttpMethod.Get, "/api/chat/conversations")
        {
            Headers = { Authorization = new("Bearer", _token) }
        };
        var listResponse = await _client.SendAsync(listRequest);
        var conversations = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        conversations.GetArrayLength().Should().BeGreaterThanOrEqualTo(concurrentCount);

        // Should complete within reasonable time (30s for 50 concurrent)
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(30_000);
    }

    [Fact]
    public async Task FiftyConcurrentGetConversations_ShouldAllSucceed()
    {
        const int concurrentCount = 50;
        var stopwatch = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, concurrentCount).Select(async _ =>
        {
            var client = _client;
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/chat/conversations")
            {
                Headers = { Authorization = new("Bearer", _token) }
            };
            return await client.SendAsync(request);
        });

        var responses = await Task.WhenAll(tasks);
        stopwatch.Stop();

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        stopwatch.ElapsedMilliseconds.Should().BeLessThan(15_000);
    }

    [Fact]
    public async Task ConcurrentLoginAttempts_ShouldAllSucceed()
    {
        const int concurrentCount = 50;
        var stopwatch = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, concurrentCount).Select(async _ =>
        {
            var client = _client;
            return await client.PostAsJsonAsync("/api/auth/login", new
            {
                Email = "admin@huyensongkhoe.com",
                Password = "admin123"
            });
        });

        var responses = await Task.WhenAll(tasks);
        stopwatch.Stop();

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        stopwatch.ElapsedMilliseconds.Should().BeLessThan(15_000);
    }

    [Fact]
    public async Task MixedConcurrentOperations_ShouldAllSucceed()
    {
        const int perOperation = 15;
        var tenantId = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";

        var allTasks = new List<Task<HttpResponseMessage>>();

        // 15 concurrent logins
        for (int i = 0; i < perOperation; i++)
        {
            allTasks.Add(Task.Run(async () =>
            {
                var client = _client;
                return await client.PostAsJsonAsync("/api/auth/login", new
                {
                    Email = "admin@huyensongkhoe.com",
                    Password = "admin123"
                });
            }));
        }

        // 15 concurrent inbound messages
        for (int i = 0; i < perOperation; i++)
        {
            allTasks.Add(Task.Run(async () =>
            {
                var client = _client;
                var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat/conversations/inbound")
                {
                    Headers = { Authorization = new("Bearer", _token) },
                    Content = JsonContent.Create(new
                    {
                        TenantId = tenantId,
                        Platform = "messenger",
                        ExternalThreadId = $"mixed-thread-{i}",
                        SenderId = $"mixed-user-{i}",
                        Content = $"Mixed test {i}"
                    })
                };
                return await client.SendAsync(request);
            }));
        }

        // 15 concurrent conversation list fetches
        for (int i = 0; i < perOperation; i++)
        {
            allTasks.Add(Task.Run(async () =>
            {
                var client = _client;
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/chat/conversations")
                {
                    Headers = { Authorization = new("Bearer", _token) }
                };
                return await client.SendAsync(request);
            }));
        }

        // 15 concurrent KB reads
        for (int i = 0; i < perOperation; i++)
        {
            allTasks.Add(Task.Run(async () =>
            {
                var client = _client;
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/kb/modules")
                {
                    Headers = { Authorization = new("Bearer", _token) }
                };
                return await client.SendAsync(request);
            }));
        }

        var responses = await Task.WhenAll(allTasks);

        foreach (var response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }
}