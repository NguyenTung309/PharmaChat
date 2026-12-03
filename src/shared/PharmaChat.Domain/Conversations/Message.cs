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
    public long Sequence { get; private set; }
    public long Revision { get; private set; } = 1;
    public string DeliveryStatus { get; private set; } = "received";
    public string? ProviderMessageId { get; private set; }
    public Guid? ClientRequestId { get; private set; }
    public long? ReplyToSequence { get; private set; }
    public Guid? PaymentImageId { get; private set; }

    public void SetPaymentImage(Guid assetId)
    {
        if (ContentType != "image" || assetId == Guid.Empty || PaymentImageId.HasValue) throw new ArgumentException("Invalid payment image.");
        PaymentImageId = assetId;
    }

    public void SetClientRequest(Guid? requestId) => ClientRequestId = requestId;
    public void SetReplyTo(long sequence) => ReplyToSequence = sequence;
    public void SetDelivery(string status, string? providerId = null)
    { DeliveryStatus = status; ProviderMessageId = providerId ?? ProviderMessageId; Revision++; Touch(); }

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
