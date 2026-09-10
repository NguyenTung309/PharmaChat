using FluentAssertions;
using PharmaChat.Infrastructure.Kb;

namespace PharmaChat.Api.Tests.Rag;

public class KbDeployServiceTests
{
    [Fact]
    public void ChunkContent_ShouldSplitCorrectly()
    {
        var content = string.Join("\n\n", Enumerable.Range(0, 10).Select(i => $"Paragraph {i}: {new string('x', 200)}"));
        var chunks = KbDeployService.ChunkContent(content);
        chunks.Should().NotBeEmpty();
        chunks.Should().AllSatisfy(c => c.Length.Should().BeLessOrEqualTo(1000));
    }

    [Fact]
    public void ChunkContent_Empty_ShouldReturnEmpty()
    {
        var chunks = KbDeployService.ChunkContent("");
        chunks.Should().BeEmpty();
    }

    [Fact]
    public void ChunkContent_Short_ShouldReturnSingleChunk()
    {
        var chunks = KbDeployService.ChunkContent("Short content");
        chunks.Should().HaveCount(1);
        chunks[0].Should().Be("Short content");
    }

    [Fact]
    public void ChunkContent_Oversized_ShouldSplit()
    {
        var content = new string('x', 2000);
        var chunks = KbDeployService.ChunkContent(content);
        chunks.Should().HaveCount(2);
        chunks.Should().AllSatisfy(c => c.Length.Should().BeLessOrEqualTo(1000));
    }

    [Fact]
    public void ChunkPointId_ShouldBeDeterministic()
    {
        var versionId = Guid.NewGuid();
        var id1 = KbDeployService.ChunkPointId(versionId, 0);
        var id2 = KbDeployService.ChunkPointId(versionId, 0);
        id1.Should().Be(id2);
    }

    [Fact]
    public void ChunkPointId_DifferentIndex_ShouldBeDifferent()
    {
        var versionId = Guid.NewGuid();
        var id1 = KbDeployService.ChunkPointId(versionId, 0);
        var id2 = KbDeployService.ChunkPointId(versionId, 1);
        id1.Should().NotBe(id2);
    }
}
