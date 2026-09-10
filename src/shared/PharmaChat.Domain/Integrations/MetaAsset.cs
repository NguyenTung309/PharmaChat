namespace PharmaChat.Domain.Integrations;

using PharmaChat.Domain.Common;

public sealed class MetaAsset : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid ConnectionId { get; private set; }
    public string AssetType { get; private set; } = string.Empty;
    public string ExternalId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string AccessTokenEnc { get; private set; } = string.Empty;
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset? LastSyncedAt { get; private set; }

    private MetaAsset() { }

    public static MetaAsset CreatePage(Guid tenantId, Guid connectionId, string externalId, string name, string accessTokenEnc, bool isDefault = false)
    {
        return new MetaAsset
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ConnectionId = connectionId,
            AssetType = "page",
            ExternalId = externalId,
            Name = name,
            AccessTokenEnc = accessTokenEnc,
            IsDefault = isDefault,
            LastSyncedAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Update(string name, string accessTokenEnc)
    {
        Name = name;
        AccessTokenEnc = accessTokenEnc;
        IsActive = true;
        LastSyncedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void SetDefault(bool isDefault)
    {
        IsDefault = isDefault;
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        IsDefault = false;
        AccessTokenEnc = string.Empty;
        Touch();
    }
}
