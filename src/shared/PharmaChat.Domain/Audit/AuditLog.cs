using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Audit;

public sealed class AuditLog : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ActorId { get; set; }
    public string ActorType { get; set; } = "system";
    public string Action { get; set; } = "";
    public Guid TargetId { get; set; }
    public Guid CorrelationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
