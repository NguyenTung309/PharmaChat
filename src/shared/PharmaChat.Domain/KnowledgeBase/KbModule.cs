namespace PharmaChat.Domain.KnowledgeBase;

using PharmaChat.Domain.Common;

public sealed class KbModule : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid? ActiveVersionId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string? OwnerRole { get; private set; }
    public string Status { get; private set; } = "active";

    private KbModule() { }

    public static KbModule Create(Guid tenantId, string code, string name, string? description = null, string? ownerRole = null)
    {
        return new KbModule
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Code = code,
            Name = name,
            Description = description,
            OwnerRole = ownerRole,
            Status = "active",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Update(string name, string? description = null)
    {
        Name = name;
        Description = description;
        Touch();
    }

    public void Archive()
    {
        Status = "archived";
        SoftDelete();
        Touch();
    }

    public void ActivateVersion(Guid versionId)
    {
        if(versionId==Guid.Empty) throw new ArgumentException("Version is required.");
        ActiveVersionId=versionId;
        Touch();
    }
}
