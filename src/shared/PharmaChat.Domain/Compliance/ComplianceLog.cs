namespace PharmaChat.Domain.Compliance;

using PharmaChat.Domain.Common;

public sealed class ComplianceLog : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid? MessageId { get; private set; }
    public string RuleCode { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string DetailJson { get; private set; } = "{}";

    private ComplianceLog() { }

    public static ComplianceLog Create(Guid tenantId, Guid conversationId, string ruleCode, string action, Guid? messageId = null)
    {
        return new ComplianceLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ConversationId = conversationId,
            MessageId = messageId,
            RuleCode = ruleCode,
            Action = action,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}
