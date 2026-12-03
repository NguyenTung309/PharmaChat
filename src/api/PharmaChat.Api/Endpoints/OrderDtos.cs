namespace PharmaChat.Api.Endpoints;

public sealed record OrdersQuery(string? Q, string? Status, DateTimeOffset From, DateTimeOffset To, int Page = 1, int PageSize = 25);
public sealed record OrderProductPreview(string Name, int Quantity, string Unit);
public sealed record OrderListItem(Guid Id, Guid ConversationId, string Code, DateTimeOffset CreatedAt,
    string RecipientName, string Phone, string TotalVnd, string PaymentStatus, long ItemCount, OrderProductPreview? FirstProduct);
public sealed record OrdersSummary(long TotalOrders, long AwaitingPayment, long CustomerReportedPaid, string CustomerReportedPaidValueVnd);
public sealed record OrdersResponse(IReadOnlyList<OrderListItem> Items, long Total, int Page, int PageSize,
    DateTimeOffset From, DateTimeOffset To, OrdersSummary Summary);

public sealed record UpdateBankSettingsRequest(string? BankBin, string? BankName, string? AccountNumber, string? AccountName);
public sealed record BankSettingsSummary(string BankBin, string BankName, string AccountNumber, string AccountName, DateTimeOffset UpdatedAt);
public sealed record BankSettingsResponse(bool Configured, BankSettingsSummary? Settings);

public sealed record ReportPaymentRequest(Guid SourceMessageId, long ExpectedModeRevision);
public sealed record OrderReferenceResponse(Guid Id, string Code, string TotalVnd, string PaymentStatus);
public sealed record OrderItemResponse(string ProductCode, string Name, string Unit, int Quantity, string PriceVnd, string LineTotalVnd, int QuotedStock, CartSourceResponse Source);
public sealed record OrderDetailResponse(Guid Id, Guid ConversationId, string Code, string TotalVnd, string PaymentStatus,
    DateTimeOffset CreatedAt, PharmaChat.Domain.Orders.OrderSnapshot Snapshot, IReadOnlyList<OrderItemResponse> Items,
    string SubtotalVnd, string FeeVnd, string DiscountVnd, string QrAvailability, MessageResponse Instruction,
    DateTimeOffset? ReportedAt, Guid? ReportActorId, string? ReportActorName, MessageResponse? ReportSource,
    string ReplyMode, long ModeRevision, string Disclaimer);
