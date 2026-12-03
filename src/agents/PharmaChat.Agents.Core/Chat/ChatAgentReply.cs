using PharmaChat.Agents.Core.Rag;

namespace PharmaChat.Agents.Core.Chat;

public sealed record ChatAgentReply(
    string Text,
    IReadOnlyList<RagChunk> Citations,
    int InputTokens,
    int OutputTokens,
    decimal UsdCost,
    long LatencyMs,
    string Intent,
    bool Blocked,
    string? BlockReason,
    string? Language = null,
    bool ToxicityBlocked = false,
    bool SpamFlagged = false,
    bool Escalate = false,
    SalesAction? SalesAction = null
);

public sealed record ChatAgentStreamChunk(string Text, bool Final, ChatAgentReply? Reply = null);
