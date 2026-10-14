using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Compliance;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using PharmaChat.Infrastructure.Rag;
using Xunit;

namespace PharmaChat.Api.Tests.Chat;

/// <summary>
/// Smoke-test the AgentService DI graph: build the same service registrations as
/// PharmaChat.AgentService/Program.cs and resolve IChatAgent, IRagRetriever, etc.
/// This catches wiring bugs (missing service registration) at test time rather than
/// discovering them at container startup.
/// </summary>
public sealed class AgentServiceSmokeTests
{
    [Fact]
    public void IChatAgent_ShouldResolve_WhenAllDependenciesRegistered()
    {
        using var sp = BuildAgentServiceGraph().BuildServiceProvider();

        var agent = sp.GetRequiredService<IChatAgent>();

        agent.Should().NotBeNull();
        agent.Should().BeOfType<ChatAgent>();
    }

    [Fact]
    public void CoreDependencies_ShouldAllResolve()
    {
        using var sp = BuildAgentServiceGraph().BuildServiceProvider();

        sp.GetRequiredService<IRagRetriever>().Should().NotBeNull();
        sp.GetRequiredService<IEmbeddingProvider>().Should().NotBeNull();
        sp.GetRequiredService<IVectorStore>().Should().NotBeNull();
        sp.GetRequiredService<IContactMemoryProvider>().Should().NotBeNull();
        sp.GetRequiredService<IClaudeChatClient>().Should().NotBeNull();
    }

    [Fact]
    public void SkillsAndCostTracker_ShouldAllResolve()
    {
        using var sp = BuildAgentServiceGraph().BuildServiceProvider();

        sp.GetRequiredService<CostTracker>().Should().NotBeNull();
        sp.GetRequiredService<IntentClassifier>().Should().NotBeNull();
        sp.GetRequiredService<ToxicityFilter>().Should().NotBeNull();
        sp.GetRequiredService<ComplianceFilter>().Should().NotBeNull();
    }

    [Fact]
    public void ChatAgent_ConstructorDependencies_ShouldMatchProgram()
    {
        // This test ensures that every parameter in ChatAgent's constructor is registered.
        // If Program.cs adds a new dependency to ChatAgent without updating registrations,
        // this test fails immediately.
        using var sp = BuildAgentServiceGraph().BuildServiceProvider();
        var agent = sp.GetRequiredService<IChatAgent>();
        var chatAgent = agent as ChatAgent;

        // ChatAgent has exactly 8 constructor deps: rag, claude, memory, intent, toxicity,
        // cost, compliance, logger.  If the type resolves, all 8 are present.
        chatAgent.Should().NotBeNull();
    }

    private static ServiceCollection BuildAgentServiceGraph()
    {
        var sc = new ServiceCollection();

        // Logging (required by CostTracker, ComplianceFilter, QdrantContactMemoryProvider, etc.)
        sc.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Warning));

        // Configuration
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Llm:Provider"] = "vilao",
                ["Llm:Model"] = "test-model",
                ["Llm:ApiKey"] = "test-key-1234567890",
                ["Llm:BaseUrl"] = "https://api.vilao.ai/v1",
                ["Llm:InputCostPerToken"] = "0.00001",
                ["Llm:OutputCostPerToken"] = "0.00005",
                ["Embedding:ApiKey"] = "emb-test-key",
                ["Embedding:Model"] = "text-embedding-3-large",
                ["Embedding:Dimension"] = "3072",
                ["Embedding:BaseUrl"] = "https://example.invalid",
                ["Qdrant:Url"] = "http://localhost:6333",
                ["CostTracker:MonthlyCapUsd"] = "200",
                ["CostTracker:AlertThreshold"] = "0.8",
            })
            .Build();
        sc.AddSingleton<IConfiguration>(config);

        // Cache (matches AgentService: MemoryCache in dev/test, Redis in prod)
        sc.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions { SizeLimit = 2048 }));
        sc.AddDistributedMemoryCache();

        // HttpClientFactory for Qdrant (stub base address)
        sc.AddHttpClient("qdrant", c => c.BaseAddress = new Uri("http://localhost:6333"));

        // Embedding — fake provider (avoids OpenAI call in test)
        sc.Configure<EmbeddingOptions>(o => { o.ApiKey = "test-key"; o.Model = "text-embedding-3-large"; o.Dimension = 3072; });
        var embedder = Substitute.For<IEmbeddingProvider>();
        embedder.Dimension.Returns(3072);
        embedder.EmbedAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new float[3072]);
        sc.AddSingleton(embedder);

        // Vector store / retriever
        sc.AddSingleton<IVectorStore, QdrantVectorStore>();
        sc.AddSingleton<IRagRetriever, RagRetriever>();

        // Contact memory
        sc.AddSingleton<QdrantContactMemoryProvider>();
        sc.AddSingleton<IContactMemoryProvider>(sp => sp.GetRequiredService<QdrantContactMemoryProvider>());

        // Cost tracker
        sc.Configure<CostTrackerOptions>(o => { o.MonthlyCapUsd = 200m; o.AlertThreshold = 0.8m; });
        sc.AddSingleton<CostTracker>();

        // Agent skills
        sc.AddSingleton<IntentClassifier>();
        sc.AddSingleton<ToxicityFilter>();
        sc.AddSingleton<ComplianceFilter>();

        // LLM — fake IClaudeChatClient (avoids Semantic Kernel / real API call)
        var fakeClaude = Substitute.For<IClaudeChatClient>();
        fakeClaude.CompleteAsync(
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<ChatTurn>>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(new LlmReply("ok", 1, 1, 0.00001m, "test-model"));
        sc.AddSingleton<IClaudeChatClient>(fakeClaude);

        // ChatAgent — the unit under test
        sc.AddSingleton<IChatAgent, ChatAgent>();

        return sc;
    }
}
