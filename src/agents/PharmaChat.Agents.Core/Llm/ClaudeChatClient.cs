using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.Agents.Core.Llm;

public sealed partial class ClaudeChatClient : IClaudeChatClient
{
    private readonly IChatCompletionService _chatCompletion;
    private readonly ILogger<ClaudeChatClient> _logger;

    public ClaudeChatClient(IChatCompletionService chatCompletion, ILogger<ClaudeChatClient> logger)
    {
        _chatCompletion = chatCompletion;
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

        var inputTokens = EstimateTokens(systemPrompt + userMessage);
        var outputTokens = EstimateTokens(reply.Content ?? string.Empty);
        var costUsd = CalculateCost(inputTokens, outputTokens);

        return new LlmReply(
            Text: reply.Content ?? string.Empty,
            InputTokens: inputTokens,
            OutputTokens: outputTokens,
            UsdCost: costUsd,
            Model: "claude-sonnet-4-6"
        );
    }

    private static int EstimateTokens(string text)
    {
        return (int)Math.Ceiling(text.Length / 4.0);
    }

    private static decimal CalculateCost(int inputTokens, int outputTokens)
    {
        const decimal inputCostPerToken = 0.000003m;
        const decimal outputCostPerToken = 0.000015m;
        return (inputTokens * inputCostPerToken) + (outputTokens * outputCostPerToken);
    }
}
