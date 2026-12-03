using PharmaChat.Domain.Common;
namespace PharmaChat.Domain.Orders;

public sealed class SalesActionReceipt : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid SourceMessageId { get; set; }
    public int ActionIndex { get; set; }
    public string PayloadHash { get; set; } = "";
    public long ResultRevision { get; set; }
    public string Outcome { get; set; } = "applied";
    public string EffectiveText { get; set; } = "";
    public Guid? OrderId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
