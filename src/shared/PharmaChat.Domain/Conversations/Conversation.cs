namespace PharmaChat.Domain.Conversations;

using PharmaChat.Domain.Common;

public sealed class Conversation : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid? ContactId { get; private set; }
    public string Platform { get; private set; } = string.Empty;
    public string ExternalThreadId { get; private set; } = string.Empty;
    public string Status { get; private set; } = "open";
    public DateTimeOffset? LastMessageAt { get; private set; }

    private Conversation() { }

    public static Conversation Create(Guid tenantId, string platform, string externalThreadId, Guid? contactId = null)
    {
        return new Conversation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Platform = platform,
            ExternalThreadId = externalThreadId,
            ContactId = contactId,
            Status = "open",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void SetContact(Guid contactId)
    {
        ContactId = contactId;
        Touch();
    }

    public void UpdateStatus(string status)
    {
        Status = status;
        Touch();
    }

    public void SetLastMessage(DateTimeOffset timestamp)
    {
        LastMessageAt = timestamp;
        Touch();
    }
}
