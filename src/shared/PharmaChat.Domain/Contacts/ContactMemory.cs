namespace PharmaChat.Domain.Contacts;

using PharmaChat.Domain.Common;

public sealed class ContactMemory : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid ContactId { get; private set; }
    public string MemoryType { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public string? EmbeddingJson { get; private set; }
    public decimal Confidence { get; private set; } = 1.0m;
    public Guid? SourceMsgId { get; private set; }

    private ContactMemory() { }

    public static ContactMemory Create(Guid tenantId, Guid contactId, string memoryType, string content, Guid? sourceMsgId = null)
    {
        return new ContactMemory
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContactId = contactId,
            MemoryType = memoryType,
            Content = content,
            SourceMsgId = sourceMsgId,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void UpdateContent(string content, decimal confidence)
    {
        Content = content;
        Confidence = confidence;
        Touch();
    }

    public void SetEmbedding(string embeddingJson)
    {
        EmbeddingJson = embeddingJson;
        Touch();
    }
}
