namespace PharmaChat.Domain.Conversations;

using PharmaChat.Domain.Common;

public sealed class Message : BaseEntity, ITenantOwned
{
    public Guid ConversationId { get; private set; }
    public Guid TenantId { get; private set; }
    public string Direction { get; private set; } = string.Empty;
    public string SenderType { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = "text";
    public string MetadataJson { get; private set; } = "{}";
    public DateTimeOffset SentAt { get; private set; }

    private Message() { }

    public static Message Create(Guid conversationId, Guid tenantId, string direction, string senderType, string content, string contentType = "text")
    {
        return new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            TenantId = tenantId,
            Direction = direction,
            SenderType = senderType,
            Content = content,
            ContentType = contentType,
            SentAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void SetMetadata(string metadataJson)
    {
        MetadataJson = metadataJson;
    }

    public void SetSentAt(DateTimeOffset sentAt)
    {
        SentAt = sentAt;
    }
}