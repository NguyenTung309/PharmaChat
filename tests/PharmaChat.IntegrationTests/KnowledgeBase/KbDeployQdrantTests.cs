using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
using Xunit;

namespace PharmaChat.IntegrationTests.KnowledgeBase;

public sealed class KbDeployQdrantTests
{
    private static ReadOnlyMemory<float> Vec3072 => new float[3072];

    private static (IEmbeddingProvider embedder, IVectorStore store, KbDeployService deploy) CreateKbDeploy()
    {
        var embedder = Substitute.For<IEmbeddingProvider>();
        embedder.Dimension.Returns(3072);
        embedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Vec3072);
        var store = Substitute.For<IVectorStore>();
        store.EnsureCollectionAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        store.UpsertAsync(Arg.Any<string>(), Arg.Any<IEnumerable<VectorRecord>>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        store.SearchAsync(Arg.Any<string>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<int>(), Arg.Any<IReadOnlyList<VectorMetadataFilter>>(), Arg.Any<CancellationToken>()).Returns(
            new List<VectorMatch>
            {
                new("id-1", 0.92f, new Dictionary<string, string> { ["kb_version_id"] = "vid-1", ["module_code"] = "san-pham", ["snippet"] = "Vitamin C giup tang suc de khang" }),
                new("id-2", 0.81f, new Dictionary<string, string> { ["kb_version_id"] = "vid-1", ["module_code"] = "san-pham", ["snippet"] = "Lieu dung 1 vien/ngay" }),
            });
        var deploy = Substitute.For<KbDeployService>(embedder, store, Substitute.For<ILogger<KbDeployService>>());
        deploy.EmbedAndUpsertAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(1));
        deploy.DeleteVectorsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        return (embedder, store, deploy);
    }

    [Fact]
    public async Task EmbedAndUpsert_ShouldChunkAndUpsertVectors()
    {
        // Use real KbDeployService for chunking behavior
        var embedder = Substitute.For<IEmbeddingProvider>();
        embedder.Dimension.Returns(3072);
        embedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Vec3072);
        var store = Substitute.For<IVectorStore>();
        var realDeploy = new KbDeployService(embedder, store, Substitute.For<ILogger<KbDeployService>>());
        var vid = Guid.NewGuid();
        var content = "Vitamin C ho tro tang cuong de khang.\n\nLieu dung 1 vien/ngay sau an.\n\nThan trong khi co tien su soi than.";

        var n = await realDeploy.EmbedAndUpsertAsync(vid, content, "san-pham", Guid.NewGuid(), CancellationToken.None);

        n.Should().BeGreaterThan(0);
        await store.Received(1).UpsertAsync("kb_versions", Arg.Is<IEnumerable<VectorRecord>>(rs => rs.Count() == n), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteVectors_ShouldUseFilterDelete()
    {
        var embedder = Substitute.For<IEmbeddingProvider>();
        var store = Substitute.For<IVectorStore>();
        var deploy = new KbDeployService(embedder, store, Substitute.For<ILogger<KbDeployService>>());
        var vid = Guid.NewGuid();

        await deploy.DeleteVectorsAsync(vid, CancellationToken.None);

        await store.Received(1).DeleteByFilterAsync("kb_versions",
            Arg.Is<IReadOnlyList<VectorMetadataFilter>>(fs => fs.Any(f => f.Field == "kb_version_id" && f.Values.Contains(vid.ToString()))),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RagRetriever_ShouldReturnChunksFromQdrant()
    {
        var embedder = Substitute.For<IEmbeddingProvider>();
        embedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ReadOnlyMemory<float>(new float[3072]));
        var store = Substitute.For<IVectorStore>();
        store.SearchAsync(Arg.Any<string>(), Arg.Any<ReadOnlyMemory<float>>(), Arg.Any<int>(), Arg.Any<IReadOnlyList<VectorMetadataFilter>?>(), Arg.Any<CancellationToken>()).Returns(
            new List<VectorMatch>
            {
                new("vid-x", 0.88f, new Dictionary<string, string> { ["kb_version_id"] = "vid-x", ["module_code"] = "san-pham", ["snippet"] = "Answer chunk" }),
            });
        var retriever = new RagRetriever(store, embedder, Substitute.For<ILogger<RagRetriever>>());
        var tenantId = Guid.NewGuid();

        var chunks = await retriever.RetrieveAsync(new RagRequest(tenantId, null, "vitamin C", 3, ["san-pham"]), CancellationToken.None);

        chunks.Should().HaveCount(1);
        chunks[0].Snippet.Should().Be("Answer chunk");
        chunks[0].Score.Should().Be(0.88f);
        await store.Received(1).SearchAsync("kb_versions", Arg.Any<ReadOnlyMemory<float>>(), 3,
            Arg.Is<IReadOnlyList<VectorMetadataFilter>?>(fs => fs != null && fs.Any(f => f.Field == "tenant_id" && f.Values.Contains(tenantId.ToString()))),
            Arg.Any<CancellationToken>());
    }
}
