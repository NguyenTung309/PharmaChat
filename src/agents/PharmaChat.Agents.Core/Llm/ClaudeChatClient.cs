using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Usage;

namespace PharmaChat.Agents.Core.Llm;

public sealed partial class ClaudeChatClient : IClaudeChatClient
{
    private readonly IChatCompletionService? _chatCompletion;
    private readonly LlmOptions _options;
    private readonly ILogger<ClaudeChatClient> _logger;
    private readonly IAiUsageRecorder _usage;

    public ClaudeChatClient(IChatCompletionService? chatCompletion, LlmOptions options, ILogger<ClaudeChatClient> logger, IAiUsageRecorder usage)
    {
        _chatCompletion = chatCompletion;
        _options = options;
        _logger = logger;
        _usage = usage;
    }

    public async Task<LlmReply> CompleteAsync(AiUsageContext usageContext, string systemPrompt, IReadOnlyList<ChatTurn> history, string userMessage, CancellationToken ct = default)
    {
        if (!_options.IsConfigured || _chatCompletion is null) throw new InvalidOperationException("LLM configuration incomplete.");
        if (LlmOptions.InputTokenBound(systemPrompt, history, userMessage) > _options.MaxInputTokens)
            throw new ArgumentException("LLM input exceeds configured limit.");
        var chatHistory = new ChatHistory(systemPrompt);

        foreach (var turn in history)
        {
            var role = turn.Role.Equals("user", System.StringComparison.Ordinal) ? AuthorRole.User : AuthorRole.Assistant;
            chatHistory.AddMessage(role, turn.Content);
        }

        chatHistory.AddMessage(AuthorRole.User, userMessage);

        var start = _options.CreateUsageStart(usageContext, "agent");
        return await AiUsageCall.RunAsync(_usage, start, async token =>
        {
            var reply = await _chatCompletion.GetChatMessageContentAsync(chatHistory,
                new OpenAIPromptExecutionSettings { MaxTokens = _options.MaxOutputTokens }, cancellationToken: token);
            var usage = reply.Metadata?.GetValueOrDefault("Usage") as OpenAI.Chat.ChatTokenUsage;
            var completion = AiUsageCall.Price(start, usage?.InputTokenCount, usage?.OutputTokenCount,
                usage?.InputTokenDetails?.CachedTokenCount, (reply.InnerContent as OpenAI.Chat.ChatCompletion)?.Id);
            if (completion.CostQuality == "unknown") _logger.LogWarning("LLM usage unavailable for model {Model}", _options.Model);
            return (new LlmReply(reply.Content ?? "", (int)(completion.InputTokens ?? 0), (int)(completion.OutputTokens ?? 0),
                completion.CalculatedUsd ?? 0, _options.Model, completion.CostQuality != "usage_priced"), completion);
        }, ct);
    }
}
