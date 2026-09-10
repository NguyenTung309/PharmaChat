namespace PharmaChat.Domain.LlmConfig;

using PharmaChat.Domain.Common;

public sealed class LlmConfig : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string ModelId { get; private set; } = string.Empty;
    public string ApiKeyEncrypted { get; private set; } = string.Empty;
    public string? BaseUrl { get; private set; }
    public int MaxTokens { get; private set; } = 4096;
    public decimal Temperature { get; private set; } = 0.7m;
    public bool IsActive { get; private set; } = true;

    private LlmConfig() { }

    public static LlmConfig Create(Guid tenantId, string provider, string modelId, string apiKeyEncrypted, string? baseUrl = null, int maxTokens = 4096, decimal temperature = 0.7m)
    {
        return new LlmConfig
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Provider = provider,
            ModelId = modelId,
            ApiKeyEncrypted = apiKeyEncrypted,
            BaseUrl = baseUrl,
            MaxTokens = maxTokens,
            Temperature = temperature,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }

    public void Update(string provider, string modelId, string apiKeyEncrypted, string? baseUrl, int maxTokens, decimal temperature)
    {
        Provider = provider;
        ModelId = modelId;
        ApiKeyEncrypted = apiKeyEncrypted;
        BaseUrl = baseUrl;
        MaxTokens = maxTokens;
        Temperature = temperature;
        Touch();
    }
}
