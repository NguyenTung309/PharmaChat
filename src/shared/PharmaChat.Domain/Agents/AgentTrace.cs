namespace PharmaChat.Domain.Agents;

using PharmaChat.Domain.Common;

public sealed class AgentTrace : BaseEntity
{
    public Guid SessionId { get; private set; }
    public string? Phase { get; private set; }
    public string? InputText { get; private set; }
    public string? OutputText { get; private set; }
    public string? ModelUsed { get; private set; }
    public int? TokensIn { get; private set; }
    public int? TokensOut { get; private set; }
    public decimal? CostUsd { get; private set; }
    public int? LatencyMs { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private AgentTrace() { }

    public static AgentTrace Create(Guid sessionId, string? phase = null, string? inputText = null, string? outputText = null)
    {
        return new AgentTrace
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            Phase = phase,
            InputText = inputText,
            OutputText = outputText,
            OccurredAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void SetLlmResult(string modelUsed, int tokensIn, int tokensOut, decimal costUsd, int latencyMs)
    {
        ModelUsed = modelUsed;
        TokensIn = tokensIn;
        TokensOut = tokensOut;
        CostUsd = costUsd;
        LatencyMs = latencyMs;
    }
}
