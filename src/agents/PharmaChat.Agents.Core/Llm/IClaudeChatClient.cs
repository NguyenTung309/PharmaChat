using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.Agents.Core.Llm;

public interface IClaudeChatClient
{
    Task<LlmReply> CompleteAsync(string systemPrompt, IReadOnlyList<ChatTurn> history, string userMessage, CancellationToken ct = default);
}

public sealed record LlmReply(
    string Text,
    int InputTokens,
    int OutputTokens,
    decimal UsdCost,
    string Model,
    bool IsEstimated = false
);
