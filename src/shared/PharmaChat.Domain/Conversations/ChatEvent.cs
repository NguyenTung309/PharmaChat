using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Conversations;

// Invalidation events are durable; clients read the authorized SQL snapshot after each change.
public sealed class ChatEvent : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public long Revision { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
