namespace PharmaChat.Domain.Auth;

using PharmaChat.Domain.Common;

public sealed class Role : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public bool IsSystem { get; private set; }

    private Role() { }

    public static Role Create(Guid tenantId, string name, string? description = null, bool isSystem = false)
    {
        return new Role
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name,
            Description = description,
            IsSystem = isSystem,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}
