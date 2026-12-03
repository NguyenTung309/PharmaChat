namespace PharmaChat.Domain.Agents;

public sealed record AiUsageContext(Guid TenantId, Guid LogicalOperationId, string Purpose,
    Guid? ConversationId = null, Guid? MessageId = null, Guid? JobId = null, Guid? KbVersionId = null,
    int AttemptNumber = 1);
