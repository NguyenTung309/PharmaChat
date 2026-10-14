using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.Agents.Core.Llm;

public sealed partial class ClaudeChatClient : IClaudeChatClient
{
    private readonly IChatCompletionService _chatCompletion;
    private readonly LlmOptions _options;
    private readonly ILogger<ClaudeChatClient> _logger;

    public ClaudeChatClient(IChatCompletionService chatCompletion, LlmOptions options, ILogger<ClaudeChatClient> logger)
    {
        _chatCompletion = chatCompletion;
        _options = options;
        _logger = logger;
    }

    public async Task<LlmReply> CompleteAsync(string systemPrompt, IReadOnlyList<ChatTurn> history, string userMessage, CancellationToken ct = default)
    {
        var chatHistory = new ChatHistory(systemPrompt);

        foreach (var turn in history)
        {
            var role = turn.Role.Equals("user", System.StringComparison.Ordinal) ? AuthorRole.User : AuthorRole.Assistant;
            chatHistory.AddMessage(role, turn.Content);
        }

        chatHistory.AddMessage(AuthorRole.User, userMessage);

        var reply = await _chatCompletion.GetChatMessageContentAsync(chatHistory, cancellationToken: ct);

        var (inputTokens, outputTokens, isEstimated) = ExtractUsage(reply, systemPrompt, userMessage);
        var costUsd = CalculateCost(inputTokens, outputTokens);

        if (isEstimated)
        {
            _logger.LogWarning(
                "LLM response for model {Model} carried no usage metadata; token counts are estimated.",
                _options.Model);
        }

        return new LlmReply(
            Text: reply.Content ?? string.Empty,
            InputTokens: inputTokens,
            OutputTokens: outputTokens,
            UsdCost: costUsd,
            Model: _options.Model,
            IsEstimated: isEstimated
        );
    }

    private static (int InputTokens, int OutputTokens, bool IsEstimated) ExtractUsage(
        ChatMessageContent reply, string systemPrompt, string userMessage)
    {
        if (reply.Metadata is not null
            && reply.Metadata.TryGetValue("Usage", out var usageObj)
            && usageObj is OpenAI.Chat.ChatTokenUsage usage)
        {
            return (usage.InputTokenCount, usage.OutputTokenCount, false);
        }

        return (EstimateTokens(systemPrompt + userMessage), EstimateTokens(reply.Content ?? string.Empty), true);
    }

    private static int EstimateTokens(string text)
    {
        return (int)Math.Ceiling(text.Length / 4.0);
    }

    private decimal CalculateCost(int inputTokens, int outputTokens)
    {
        return (inputTokens * _options.InputCostPerToken) + (outputTokens * _options.OutputCostPerToken);
    }
}
