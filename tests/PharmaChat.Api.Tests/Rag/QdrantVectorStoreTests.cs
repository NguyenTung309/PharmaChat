using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Infrastructure.Rag;
using Xunit;

namespace PharmaChat.Api.Tests.Rag;

public class QdrantVectorStoreTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public readonly List<string> Urls = new();
        public readonly List<string?> Bodies = new();
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;

        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) => _responseFactory = responseFactory;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri?.ToString() ?? "");
            Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(ct));
            return _responseFactory(request);
        }
    }

    private static QdrantVectorStore BuildStore(RecordingHandler handler)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("qdrant", c => c.BaseAddress = new Uri("http://localhost:6333"))
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        var sp = services.BuildServiceProvider();
        var factory = sp.GetRequiredService<IHttpClientFactory>();
        return new QdrantVectorStore(factory, Substitute.For<ILogger<QdrantVectorStore>>());
    }

    [Fact]
    public async Task EnsureCollectionAsync_ExistingCollection_ShouldNotCreate()
    {
        var handler = new RecordingHandler(_ =>
        {
            if (_.Method == HttpMethod.Get) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var store = BuildStore(handler);

        await store.EnsureCollectionAsync("kb_versions", 3072);

        handler.Urls.Should().ContainSingle().Which.Should().Contain("/collections/kb_versions");
        handler.Urls.Should().NotContain(u => u.Contains("PUT"));
        handler.Bodies.Last().Should().BeNull();
    }

    [Fact]
    public async Task EnsureCollectionAsync_MissingCollection_ShouldCreateWithCosineDistance()
    {
        var handler = new RecordingHandler(req =>
        {
            if (req.Method == HttpMethod.Get) return new HttpResponseMessage(HttpStatusCode.NotFound);
            if (req.Method == HttpMethod.Put) return new HttpResponseMessage(HttpStatusCode.OK);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var store = BuildStore(handler);

        await store.EnsureCollectionAsync("kb_versions", 3072);

        handler.Urls.Should().Contain(u => u.Contains("/collections/kb_versions"));
        var created = handler.Bodies.Last(b => b is not null)!;
        created.Should().Contain("\"distance\":\"Cosine\"");
        created.Should().Contain("\"size\":3072");
    }

    [Fact]
    public async Task DeleteByFilterAsync_ShouldPostFilterBody()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var store = BuildStore(handler);

        var filters = new List<VectorMetadataFilter> { new("kb_version_id", ["abc-123"]) };
        await store.DeleteByFilterAsync("kb_versions", filters);

        handler.Urls.Single().Should().Contain("/collections/kb_versions/points/delete");
        var body = handler.Bodies.Single()!;
        body.Should().Contain("kb_version_id");
        body.Should().Contain("abc-123");
        body.Should().NotContain("\"points\"");
    }

    [Fact]
    public async Task SearchAsync_ShouldIncludeFilterAndPayloadFlag()
    {
        var handler = new RecordingHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"result\":[]}", Encoding.UTF8, "application/json")
            });
        var store = BuildStore(handler);

        var filters = new List<VectorMetadataFilter> { new("tenant_id", ["tid"]) };
        var result = await store.SearchAsync("kb_versions", new float[] { 0.1f, 0.2f, 0.3f }, topK: 5, filters);

        result.Should().BeEmpty();
        var body = handler.Bodies.Single()!;
        var doc = JsonDocument.Parse(body);
        doc.RootElement.TryGetProperty("filter", out _).Should().BeTrue();
        doc.RootElement.TryGetProperty("with_payload", out var wp).Should().BeTrue();
        wp.GetBoolean().Should().BeTrue();
    }
}
