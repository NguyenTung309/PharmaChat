namespace PharmaChat.Domain.LlmConfig;

using PharmaChat.Domain.Common;

public sealed class EmbeddingConfig : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string ModelId { get; private set; } = string.Empty;
    public string ApiKeyEncrypted { get; private set; } = string.Empty;
    public string? BaseUrl { get; private set; }
    public int Dimension { get; private set; } = 3072;
    public bool IsActive { get; private set; } = true;

    private EmbeddingConfig() { }

    public static EmbeddingConfig Create(Guid tenantId, string provider, string modelId, string apiKeyEncrypted, string? baseUrl = null, int dimension = 3072)
    {
        return new EmbeddingConfig
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Provider = provider,
            ModelId = modelId,
            ApiKeyEncrypted = apiKeyEncrypted,
            BaseUrl = baseUrl,
            Dimension = dimension,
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

    public void Update(string provider, string modelId, string apiKeyEncrypted, string? baseUrl, int dimension)
    {
        Provider = provider;
        ModelId = modelId;
        ApiKeyEncrypted = apiKeyEncrypted;
        BaseUrl = baseUrl;
        Dimension = dimension;
        Touch();
    }
}
