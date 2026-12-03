using PharmaChat.Domain.Common;
namespace PharmaChat.Domain.KnowledgeBase;

public sealed class KbPublishOperation : ITenantOwned
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public Guid RequestId { get; init; }
    public Guid JobId { get; init; }
    public string Action { get; init; } = "deploy";
    public Guid VersionId { get; init; }
    public Guid ModuleId { get; init; }
    public Guid? ExpectedActiveVersionId { get; init; }
    public string ContentMd { get; init; } = "";
    public string ContentChecksum { get; init; } = "";
    public string ModuleCode { get; init; } = "";
    public string GenerationJson { get; init; } = "";
    public Guid? ActorId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? AppliedAt { get; init; }
}
