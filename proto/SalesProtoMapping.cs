using Core = PharmaChat.Agents.Core.Chat;

namespace PharmaChat.AgentService;

public static class SalesProtoMapping
{
    public static SalesCustomer ToProto(Core.SalesCustomerPatch value)
    {
        var result = new SalesCustomer();
        if (value.RecipientName is not null) result.RecipientName = value.RecipientName;
        if (value.Phone is not null) result.Phone = value.Phone;
        if (value.Address is not null) result.Address = value.Address;
        return result;
    }
    public static Core.SalesCustomerPatch FromProto(SalesCustomer? value) => new(
        value?.HasRecipientName == true ? value.RecipientName : null,
        value?.HasPhone == true ? value.Phone : null, value?.HasAddress == true ? value.Address : null);
    public static SalesCart ToProto(Core.SalesCartContext value)
    {
        var result = new SalesCart { Revision = value.Revision, Customer = ToProto(value.Customer) };
        result.Items.AddRange(value.Items.Select(i => new SalesCartItem { ProductCode = i.ProductCode, Name = i.Name, Unit = i.Unit, Quantity = i.Quantity, PriceVnd = i.PriceVnd }));
        if (value.QuoteRevision.HasValue) result.QuoteRevision = value.QuoteRevision.Value;
        if (value.QuoteFingerprint is not null) result.QuoteFingerprint = value.QuoteFingerprint;
        return result;
    }
    public static Core.SalesCartContext? FromProto(SalesCart? value)
    {
        if (value is null) return null;
        if (value.Revision < 0) throw new ArgumentException("invalid_cart_revision");
        return new(value.Revision, FromProto(value.Customer), value.Items.Select(i => new Core.SalesCartItem(i.ProductCode, i.Name, i.Unit, i.Quantity, i.PriceVnd)).ToArray(),
            value.HasQuoteRevision ? value.QuoteRevision : null, value.HasQuoteFingerprint ? value.QuoteFingerprint : null);
    }
    public static SalesAction ToProto(Core.SalesAction value)
    {
        var result = new SalesAction { Kind = (SalesActionKind)(int)value.Kind, SourceMessageId = value.SourceMessageId.ToString(),
            ExpectedCartRevision = value.ExpectedCartRevision, Customer = ToProto(value.Customer) };
        result.Items.AddRange(value.Items.Select(i => new SalesItemUpdate { ProductCode = i.ProductCode, Quantity = i.Quantity, EvidenceRef = i.EvidenceRef }));
        if (value.QuoteRevision.HasValue) result.QuoteRevision = value.QuoteRevision.Value;
        if (value.QuoteFingerprint is not null) result.QuoteFingerprint = value.QuoteFingerprint;
        if (value.OrderCode is not null) result.OrderCode = value.OrderCode;
        return result;
    }
    public static Core.SalesAction? FromProto(SalesAction? value)
    {
        if (value is null) return null;
        var kind = (Core.SalesActionKind)(int)value.Kind;
        if (!Enum.IsDefined(kind) || kind == Core.SalesActionKind.Unspecified || !value.HasExpectedCartRevision || value.ExpectedCartRevision < 0 ||
            !Guid.TryParse(value.SourceMessageId, out var source) || source == Guid.Empty) throw new ArgumentException("invalid_sales_action");
        return new(kind, source, value.ExpectedCartRevision, FromProto(value.Customer), value.Items.Select(i => new Core.SalesItemUpdate(i.ProductCode, i.Quantity, i.EvidenceRef)).ToArray(),
            value.HasQuoteRevision ? value.QuoteRevision : null, value.HasQuoteFingerprint ? value.QuoteFingerprint : null, value.HasOrderCode ? value.OrderCode : null);
    }
}
