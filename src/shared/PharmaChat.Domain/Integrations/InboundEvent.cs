using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Integrations;

public sealed class InboundEvent : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string PageId { get; set; } = "";
    public string ProviderMessageId { get; set; } = "";
    public Guid ConversationId { get; set; }
    public Guid MessageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
