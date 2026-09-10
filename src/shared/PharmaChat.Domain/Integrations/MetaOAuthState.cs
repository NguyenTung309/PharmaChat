namespace PharmaChat.Domain.Integrations;

using PharmaChat.Domain.Common;

public sealed class MetaOAuthState : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public string StateHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    private MetaOAuthState() { }

    public static MetaOAuthState Create(Guid tenantId, Guid userId, string stateHash, DateTimeOffset expiresAt)
    {
        return new MetaOAuthState
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            StateHash = stateHash,
            ExpiresAt = expiresAt,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public bool TryConsume()
    {
        if (ConsumedAt.HasValue || ExpiresAt <= DateTimeOffset.UtcNow)
            return false;
        ConsumedAt = DateTimeOffset.UtcNow;
        return true;
    }
}
