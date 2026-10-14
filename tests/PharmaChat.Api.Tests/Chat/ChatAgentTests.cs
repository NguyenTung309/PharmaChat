using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Compliance;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public class ChatAgentTests
{
    private readonly IRagRetriever _rag;
    private readonly IClaudeChatClient _claude;
    private readonly IContactMemoryProvider _memory;
    private readonly IntentClassifier _intent;
    private readonly ToxicityFilter _toxicity;
    private readonly CostTracker _cost;
    private readonly ComplianceFilter _compliance;
    private readonly ChatAgent _agent;

    public ChatAgentTests()
    {
        _rag = Substitute.For<IRagRetriever>();
        _claude = Substitute.For<IClaudeChatClient>();
        _memory = new NullContactMemoryProvider();
        _intent = new IntentClassifier();
        _toxicity = new ToxicityFilter();
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        _cost = new CostTracker(
            cache,
            Options.Create(new CostTrackerOptions { MonthlyCapUsd = 200m }),
            Substitute.For<ILogger<CostTracker>>());
        _compliance = new ComplianceFilter(Substitute.For<ILogger<ComplianceFilter>>());
        _agent = new ChatAgent(_rag, _claude, _memory, _intent, _toxicity, _cost, _compliance, Substitute.For<ILogger<ChatAgent>>());
    }

    [Fact]
    public async Task ReplyAsync_ProductInquiry_ShouldReturnProductInfo()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Boganic Premium la san pham bo gan", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("Boganic Premium ho tro men gan", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "Boganic Premium co tac dung gi?", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeFalse();
        result.Intent.Should().Be("product_inquiry");
        result.Text.Should().Contain("Boganic Premium");
    }

    [Fact]
    public async Task ReplyAsync_Toxicity_ShouldBlock()
    {
        var tenantId = Guid.NewGuid();
        var request = new ChatAgentRequest(tenantId, null, null, "Chet that roi", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeTrue();
        result.BlockReason.Should().Contain("toxicity");
    }

    [Fact]
    public async Task ReplyAsync_CostCap_ShouldBlock()
    {
        var tenantId = Guid.NewGuid();
        await _cost.RecordCostAsync(tenantId, 200m);

        var request = new ChatAgentRequest(tenantId, null, null, "Xin chao", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeTrue();
        result.BlockReason.Should().Contain("cost_cap");
    }

    [Fact]
    public async Task ReplyAsync_ProductInquiry_ShouldIncludeDisclaimer()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Boganic Premium", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("San pham nay tot", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "Boganic Premium co tac dung gi?", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Text.Should().Contain("Tham khao y kien bac si");
    }

    [Fact]
    public async Task ReplyAsync_WithContactFacts_ShouldIncludeInContext()
    {
        var tenantId = Guid.NewGuid();
        var facts = new List<string> { "Khach bi benh gan", "Da mua Boganic Premium" };
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Boganic Premium ho tro men gan", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("Chao ban, minh goi y Boganic Premium", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "Goi y san pham", Array.Empty<ChatTurn>(), ContactFacts: facts);
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeFalse();
        await _claude.Received(1).CompleteAsync(
            Arg.Is<string>(s => s.Contains("Khach bi benh gan")),
            Arg.Any<IReadOnlyList<ChatTurn>>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReplyAsync_ParallelRagAndMemory_ShouldComplete()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Test content", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("Test reply", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "Test", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeFalse();
        await _rag.Received(1).RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReplyAsync_RxQuestion_ShouldBlockWithoutCallingLLM()
    {
        var tenantId = Guid.NewGuid();
        var request = new ChatAgentRequest(tenantId, null, null, "Toi can mua thuoc ke don", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeTrue();
        result.BlockReason.Should().Be("RX_BLOCKED");
        result.Text.Should().Contain("lien he bac si");
        await _claude.DidNotReceive().CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReplyAsync_SevereSymptom_ShouldEscalateWithoutCallingLLM()
    {
        var tenantId = Guid.NewGuid();
        var request = new ChatAgentRequest(tenantId, null, null, "Toi bi dau nguc qua", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Escalate.Should().BeTrue();
        result.Text.Should().Contain("lien he bac si ngay");
        await _claude.DidNotReceive().CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReplyAsync_CureClaim_ShouldSanitizeResponse()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Test", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("San pham nay dam bao chua benh", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "San pham nay chua duoc khong?", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Text.Should().NotContain("dam bao chua benh");
        result.Text.Should().Contain("Tham khao y kien bac si");
    }

    [Fact]
    public async Task ReplyAsync_WhitelistPhrase_ShouldPassToLLM()
    {
        var tenantId = Guid.NewGuid();
        _rag.RetrieveAsync(Arg.Any<RagRequest>(), Arg.Any<CancellationToken>())
            .Returns(new List<RagChunk> { new("v1", "KB-01", "Boganic Premium ho tro men gan", 0.9f) });
        _claude.CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LlmReply("San pham nay khong tac dung phu", 100, 50, 0.001m, "claude-sonnet-4-6"));

        var request = new ChatAgentRequest(tenantId, null, null, "San pham nay khong tac dung phu", Array.Empty<ChatTurn>());
        var result = await _agent.ReplyAsync(request);

        result.Blocked.Should().BeFalse();
        await _claude.Received(1).CompleteAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<ChatTurn>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
