namespace PharmaChat.Domain.Integrations;

using PharmaChat.Domain.Common;

public sealed class MetaConfig : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string AppId { get; private set; } = string.Empty;
    public string? AppSecretEnc { get; private set; }
    public string? ConfigId { get; private set; }
    public string? WebhookToken { get; private set; }
    public string? RedirectUri { get; private set; }

    private MetaConfig() { }

    public static MetaConfig Create(Guid tenantId, string appId, string? appSecretEnc = null, string? configId = null)
    {
        return new MetaConfig
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AppId = appId,
            AppSecretEnc = appSecretEnc,
            ConfigId = configId,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void UpdateCredentials(string appId, string? appSecretEnc, string? configId, string? redirectUri)
    {
        AppId = appId;
        AppSecretEnc = appSecretEnc;
        ConfigId = configId;
        RedirectUri = redirectUri;
        Touch();
    }
}
