namespace PharmaChat.Domain.Agents;

using PharmaChat.Domain.Common;

public sealed class AgentSession : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid? ConversationId { get; private set; }
    public string AgentCode { get; private set; } = string.Empty;
    public string Status { get; private set; } = "running";
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    private AgentSession() { }

    public static AgentSession Create(Guid tenantId, string agentCode, Guid? conversationId = null)
    {
        return new AgentSession
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AgentCode = agentCode,
            ConversationId = conversationId,
            Status = "running",
            StartedAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Complete()
    {
        Status = "completed";
        FinishedAt = DateTimeOffset.UtcNow;
    }

    public void Fail()
    {
        Status = "error";
        FinishedAt = DateTimeOffset.UtcNow;
    }
}
