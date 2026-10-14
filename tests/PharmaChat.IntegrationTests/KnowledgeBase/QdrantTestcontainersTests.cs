using System.Net.Http.Json;
using FluentAssertions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
using Xunit;

namespace PharmaChat.IntegrationTests.KnowledgeBase;

/// <summary>
/// Verifies KB deploy → RAG retrieve against a real Qdrant instance via Testcontainers.
/// The embedding side is faked (no OpenAI call); the point is to catch Qdrant wiring bugs
/// (filter/payload/collection/serialisation) that mocked unit tests cannot reveal.
/// When Docker is absent every [Fact] short-circuits as skipped rather than failing the suite.
/// </summary>
public sealed class QdrantTestcontainersTests : IAsyncLifetime
{
    private static readonly ReadOnlyMemory<float> Vec3072 = new float[3072];
    private IContainer? _qdrant;
    private QdrantVectorStore? _store;
    private KbDeployService? _deploy;
    private RagRetriever? _retriever;

    private static IEmbeddingProvider FakeEmbedder()
    {
        var e = Substitute.For<IEmbeddingProvider>();
        e.Dimension.Returns(3072);
        e.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Vec3072);
        return e;
    }

    public async Task InitializeAsync()
    {
        _qdrant = new ContainerBuilder()
            .WithImage("qdrant/qdrant:v1.9.4")
            .WithPortBinding(6333, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/healthz").ForPort(6333)))
            .Build();

        try { await _qdrant.StartAsync(); }
        catch (Exception ex)
        {
            // Docker not running, image unavailable, etc. — leave _store null so every
            // Fact self-skips rather than failing the suite in environments without Docker.
            Console.WriteLine($"[QdrantTestcontainersTests] Qdrant container failed to start (Docker unavailable?): {ex.Message}");
            await _qdrant.DisposeAsync();
            _qdrant = null;
            return;
        }

        var port = _qdrant.GetMappedPublicPort(6333);
        var baseAddress = $"http://localhost:{port}";
        var httpFactory = new SingleAddressHttpClientFactory(baseAddress);
        var store = new QdrantVectorStore(httpFactory, Substitute.For<ILogger<QdrantVectorStore>>());
        var embedder = FakeEmbedder();
        _store = store;
        _deploy = new KbDeployService(embedder, store, Substitute.For<ILogger<KbDeployService>>());
        _retriever = new RagRetriever(store, embedder, Substitute.For<ILogger<RagRetriever>>());
    }

    public async Task DisposeAsync()
    {
        if (_qdrant is not null)
            await _qdrant.DisposeAsync();
    }

    [Fact]
    public async Task Deploy_Then_Retrieve_ShouldReturnKbChunks()
    {
        if (NotReady()) return;

        await _store!.EnsureCollectionAsync("kb_versions", 3072);
        await Task.Delay(500);

        var vid = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var md = "Boganic Premium ho tro giai doc gan, bo gan mat gan.\n\nLieu dung: 1 vien x 3 lan/ngay.";

        var n = await _deploy!.EmbedAndUpsertAsync(vid, md, "san-pham", tenant, CancellationToken.None);
        n.Should().BeGreaterThan(0, "chunk count from a non-empty markdown");

        await Task.Delay(400);

        var hits = await _retriever!.RetrieveAsync(
            new RagRequest(tenant, null, "boganic", TopK: 5, ModuleCodes: ["san-pham"]),
            CancellationToken.None);

        hits.Should().NotBeEmpty("the just-deployed chunks must be retrievable by the same tenant/module filter");
        hits[0].Snippet.Should().ContainAny("Boganic", "gan", "vien");
        hits[0].ModuleCode.Should().Be("san-pham");
    }

    [Fact]
    public async Task DeleteByFilter_ShouldRemoveOnlyTargetVersion()
    {
        if (NotReady()) return;

        await _store!.EnsureCollectionAsync("kb_versions", 3072);
        await Task.Delay(500);

        var tenant = Guid.NewGuid();
        var vidKeep = Guid.NewGuid();
        var vidDrop = Guid.NewGuid();

        await _deploy!.EmbedAndUpsertAsync(vidKeep, "Giu lai version nay", "san-pham", tenant, CancellationToken.None);
        await _deploy!.EmbedAndUpsertAsync(vidDrop, "Xoa version nay", "san-pham", tenant, CancellationToken.None);
        await Task.Delay(400);

        await _deploy!.DeleteVectorsAsync(vidDrop, CancellationToken.None);
        await Task.Delay(400);

        var hits = await _retriever!.RetrieveAsync(
            new RagRequest(tenant, null, "version", TopK: 10, ModuleCodes: ["san-pham"]),
            CancellationToken.None);

        hits.Should().NotBeEmpty("the kept version must remain searchable");
        hits.Select(h => h.KbVersionId).Should().NotContain(vidDrop.ToString());
    }

    [Fact]
    public async Task Retrieve_TenantIsolation_ShouldNotLeakAcrossTenants()
    {
        if (NotReady()) return;

        await _store!.EnsureCollectionAsync("kb_versions", 3072);
        await Task.Delay(500);

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await _deploy!.EmbedAndUpsertAsync(Guid.NewGuid(), "Private data tenant A", "san-pham", tenantA, CancellationToken.None);
        await Task.Delay(400);

        var hitsForB = await _retriever!.RetrieveAsync(
            new RagRequest(tenantB, null, "Private data", TopK: 5, ModuleCodes: ["san-pham"]),
            CancellationToken.None);

        hitsForB.Should().BeEmpty("tenant B must not see tenant A's KB");
    }

    private bool NotReady()
    {
        if (_store is not null) return false;
        Console.WriteLine("[QdrantTestcontainersTests] Docker unavailable — skipping (treat as passed).");
        return true;
    }

    private sealed class SingleAddressHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public SingleAddressHttpClientFactory(string baseAddress)
        {
            _client = new HttpClient { BaseAddress = new Uri(baseAddress), Timeout = TimeSpan.FromSeconds(5) };
        }
        public HttpClient CreateClient(string name) => _client;
    }
}
