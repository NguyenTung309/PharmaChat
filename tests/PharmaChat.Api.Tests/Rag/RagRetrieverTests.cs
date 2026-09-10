using FluentAssertions;
using NSubstitute;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Api.Tests.Rag;

public class RagRetrieverTests
{
    private readonly IVectorStore _store;
    private readonly IEmbeddingProvider _embedder;
    private readonly RagRetriever _retriever;

    public RagRetrieverTests()
    {
        _store = Substitute.For<IVectorStore>();
        _embedder = Substitute.For<IEmbeddingProvider>();
        _retriever = new RagRetriever(_store, _embedder, Substitute.For<Microsoft.Extensions.Logging.ILogger<RagRetriever>>());
    }

    [Fact]
    public async Task RetrieveAsync_EmptyQuery_ShouldReturnEmpty()
    {
        var request = new RagRequest(Guid.NewGuid(), null, "");
        var result = await _retriever.RetrieveAsync(request);
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task RetrieveAsync_WithQuery_ShouldReturnChunks()
    {
        var tenantId = Guid.NewGuid();
        var query = "Boganic Premium";
        var vector = new float[3072];
        
        _embedder.EmbedAsync(query, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ReadOnlyMemory<float>(vector)));

        _store.SearchAsync(
            Arg.Any<string>(),
            Arg.Any<ReadOnlyMemory<float>>(),
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<VectorMetadataFilter>>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<VectorMatch>>(new List<VectorMatch>
            {
                new("id1", 0.95f, new Dictionary<string, string>
                {
                    ["kb_version_id"] = Guid.NewGuid().ToString(),
                    ["module_code"] = "KB-01",
                    ["snippet"] = "Boganic Premium la san pham..."
                })
            }));

        var result = await _retriever.RetrieveAsync(new RagRequest(tenantId, null, query));

        result.Should().HaveCount(1);
        result[0].Score.Should().Be(0.95f);
        result[0].ModuleCode.Should().Be("KB-01");
    }

    [Fact]
    public async Task RetrieveAsync_Exception_ShouldReturnEmpty()
    {
        _embedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ReadOnlyMemory<float>>(new Exception("Qdrant down")));

        var result = await _retriever.RetrieveAsync(new RagRequest(Guid.NewGuid(), null, "test"));
        result.Should().BeEmpty();
    }
}
