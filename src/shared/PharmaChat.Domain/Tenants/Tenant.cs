namespace PharmaChat.Domain.Tenants;

using PharmaChat.Domain.Common;

public sealed class Tenant : AggregateRoot
{
    public string Slug { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PlanName { get; private set; } = "free";
    public bool IsActive { get; private set; } = true;
    public string SettingsJson { get; private set; } = "{}";

    private Tenant() { }

    public static Tenant Create(string slug, string displayName, string planName = "free")
    {
        return new Tenant
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            DisplayName = displayName,
            PlanName = planName,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public static Tenant Create(Guid id, string slug, string displayName, string planName = "free")
    {
        return new Tenant
        {
            Id = id,
            Slug = slug,
            DisplayName = displayName,
            PlanName = planName,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Update(string displayName, string? planName = null)
    {
        DisplayName = displayName;
        if (planName is not null) PlanName = planName;
        Touch();
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        Touch();
    }

    public void UpdateSettings(string settingsJson)
    {
        SettingsJson = settingsJson;
        Touch();
    }
}
