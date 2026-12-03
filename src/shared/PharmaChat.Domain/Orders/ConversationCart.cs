using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Orders;

public sealed class ConversationCart : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public long Revision { get; set; }
    public string? RecipientName { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string CheckState { get; set; } = "needs_validation";
    public string? CheckReason { get; set; }
    public long? FeeVnd { get; set; }
    public long? DiscountVnd { get; set; }
    public long? QuotedTotalVnd { get; set; }
    public string? FeePolicyJson { get; set; }
    public long QuoteRevision { get; set; }
    public string? QuoteFingerprint { get; set; }
    public long? QuoteCartRevision { get; set; }
    public long? QuoteModeRevision { get; set; }
    public Guid? QuoteMessageId { get; set; }
    public long? QuoteSentInboundFloor { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<ConversationCartItem> Items { get; set; } = [];
}

public sealed class ConversationCartItem : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid CartId { get; set; }
    public string ProductCode { get; set; } = "";
    public string NormalizedCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public long PriceVnd { get; set; }
    public int StockQuantity { get; set; }
    public int Quantity { get; set; }
    public Guid ModuleId { get; set; }
    public string ModuleCode { get; set; } = "";
    public Guid VersionId { get; set; }
    public Guid GenerationId { get; set; }
    public int ChunkIndex { get; set; }
    public string ContentHash { get; set; } = "";
    public string ChunkHash { get; set; } = "";
    public string RowHash { get; set; } = "";
}
