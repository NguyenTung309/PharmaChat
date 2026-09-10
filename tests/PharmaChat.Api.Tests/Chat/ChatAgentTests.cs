using FluentAssertions;
using NSubstitute;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public class ChatAgentTests
{
    private readonly IRagRetriever _rag;
    private readonly IClaudeChatClient _claude;
    private readonly IntentClassifier _intent;
    private readonly ToxicityFilter _toxicity;
    private readonly CostTracker _cost;
    private readonly ChatAgent _agent;

    public ChatAgentTests()
    {
        _rag = Substitute.For<IRagRetriever>();
        _claude = Substitute.For<IClaudeChatClient>();
        _intent = new IntentClassifier();
        _toxicity = new ToxicityFilter();
        _cost = new CostTracker(Substitute.For<Microsoft.Extensions.Logging.ILogger<CostTracker>>());
        _agent = new ChatAgent(_rag, _claude, _intent, _toxicity, _cost, Substitute.For<Microsoft.Extensions.Logging.ILogger<ChatAgent>>());
    }

    [Fact]
    public async Task ReplyAsync_ProductInquiry_ShouldReturnProductInfo()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new(""v1"", ""KB-01"", ""Boganic Premium la san pham bo gan"", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply(""Boganic Premium ho tro men gan"", 100, 50, 0.001m, ""claude-sonnet-4-6""));

        var request = new ChatAgentRequest(tenantId, null, null, ""Boganic Premium co tac dung gi?"", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeFalse();
        result.Intent.Should().Be(""product_inquiry"");
        result.Text.Should().Contain(""Boganic Premium"");
    }

    [Fact]
    public async Task ReplyAsync_Toxicity_ShouldBlock()
    {
        var tenantId = Guid.NewGuid();
        var request = new ChatAgentRequest(tenantId, null, null, ""Chet that roi"", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeTrue();
        result.BlockReason.Should().Contain(""toxicity"");
    }

    [Fact]
    public async Task ReplyAsync_CostCap_ShouldBlock()
    {
        var tenantId = Guid.NewGuid();
        _cost.RecordCost(tenantId, 200m);

        var request = new ChatAgentRequest(tenantId, null, null, ""Xin chao"", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeTrue();
        result.BlockReason.Should().Contain(""cost_cap"");
    }

    [Fact]
    public async Task ReplyAsync_ProductInquiry_ShouldIncludeDisclaimer()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new(""v1"", ""KB-01"", ""Boganic Premium"", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply(""San pham nay tot"", 100, 50, 0.001m, ""claude-sonnet-4-6""));

        var request = new ChatAgentRequest(tenantId, null, null, ""Boganic Premium co tac dung gi?"", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Text.Should().Contain(""Tham khao y kien bac si"");
    }
}
