namespace PharmaChat.Domain.Contacts;

using PharmaChat.Domain.Common;

public sealed class Contact : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    /// <summary>Platform-scoped external ID (e.g. Messenger PSID). Scoped by (TenantId, ExternalId).</summary>
    public string? ExternalId { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string Locale { get; private set; } = "vi-VN";
    public int LifetimeScore { get; private set; }
    public string MetaJson { get; private set; } = "{}";

    private Contact() { }

    public static Contact Create(Guid tenantId, string displayName, string? phone = null, string? email = null, string? externalId = null)
    {
        return new Contact
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            DisplayName = displayName,
            ExternalId = externalId,
            Phone = phone,
            Email = email,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void UpdateScore(int delta)
    {
        LifetimeScore += delta;
        Touch();
    }

    public void Update(string displayName, string? phone = null, string? email = null)
    {
        DisplayName = displayName;
        Phone = phone;
        Email = email;
        Touch();
    }
}
