namespace PharmaChat.Domain.Integrations;

using PharmaChat.Domain.Common;

public sealed class MetaConnection : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string ClientBusinessId { get; private set; } = string.Empty;
    public string SystemUserId { get; private set; } = string.Empty;
    public string TokenType { get; private set; } = "business_integration_system_user";
    public string AccessTokenEnc { get; private set; } = string.Empty;
    public string GrantedScopesJson { get; private set; } = "[]";
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? DataAccessExpiresAt { get; private set; }
    public string Status { get; private set; } = "active";
    public string? LastError { get; private set; }
    public DateTimeOffset? LastValidatedAt { get; private set; }

    private MetaConnection() { }

    public static MetaConnection Create(Guid tenantId, string clientBusinessId, string systemUserId, string accessTokenEnc, string grantedScopesJson)
    {
        return new MetaConnection
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ClientBusinessId = clientBusinessId,
            SystemUserId = systemUserId,
            AccessTokenEnc = accessTokenEnc,
            GrantedScopesJson = grantedScopesJson,
            Status = "active",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void UpdateAuthorization(string clientBusinessId, string systemUserId, string accessTokenEnc, string grantedScopesJson, DateTimeOffset? expiresAt, DateTimeOffset? dataAccessExpiresAt)
    {
        ClientBusinessId = clientBusinessId;
        SystemUserId = systemUserId;
        AccessTokenEnc = accessTokenEnc;
        GrantedScopesJson = grantedScopesJson;
        ExpiresAt = expiresAt;
        DataAccessExpiresAt = dataAccessExpiresAt;
        Status = "active";
        LastError = null;
        Touch();
    }

    public void MarkHealthy()
    {
        Status = "active";
        LastError = null;
        LastValidatedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void RequireReconnect(string error)
    {
        Status = "reconnect_required";
        LastError = error;
        Touch();
    }

    public void Disconnect()
    {
        AccessTokenEnc = string.Empty;
        Status = "disconnected";
        ExpiresAt = null;
        DataAccessExpiresAt = null;
        Touch();
    }
}
