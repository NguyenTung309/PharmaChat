namespace PharmaChat.Api.Endpoints;

// Request DTOs
public record SendMessageRequest(string Content, Guid? ClientRequestId = null, long? ExpectedModeRevision = null);
public record ChangeModeRequest(long ExpectedRevision);
public record ConversationModeResponse(string ReplyMode, long ModeRevision, DateTimeOffset? ModeChangedAt, Guid? ModeChangedBy);
public record ModeCounts(int All, int Ai, int Human);
public record ConversationListPage(IReadOnlyList<ConversationResponse> Items, int Total, int Page, int PageSize, ModeCounts ModeCounts);
public record AssignConversationRequest(Guid? SaleId);

// Response DTOs
public record ConversationResponse(
    Guid Id, 
    string Platform, 
    ContactInfo Contact, 
    MessageResponse? LastMessage, 
    string Status, 
    Guid? AssignedTo, 
    DateTimeOffset LastMessageAt, long Revision = 0, string ReplyMode = "ai", long ModeRevision = 0,
    string? PageId = null, string? PageName = null, bool NeedsAttention = false);

public record ConversationDetailResponse(
    Guid Id, 
    string Platform, 
    ContactInfo Contact, 
    List<MessageResponse> Messages, 
    CustomerMemoryResponse? Memory, long Revision = 0, bool AgentProcessing = false,
    string ReplyMode = "ai", long ModeRevision = 0, DateTimeOffset? ModeChangedAt = null, Guid? ModeChangedBy = null,
    string? PageName = null, string? ModeChangedByName = null, CartResponse? Cart = null, IReadOnlyList<OrderReferenceResponse>? Orders = null);

public record CartRecipientResponse(string? Name, string? Phone, string? Address);
public record CartSourceResponse(Guid ModuleId, string ModuleCode, Guid VersionId, Guid GenerationId, int ChunkIndex,
    string ContentHash, string ChunkHash, string RowHash);
public record CartItemResponse(string ProductCode, string Name, string Unit, int Quantity, string PriceVnd,
    string QuotedSubtotalVnd, CartSourceResponse Source);
public record CartResponse(long Revision, CartRecipientResponse Recipient, IReadOnlyList<CartItemResponse> Items,
    string QuotedSubtotalVnd, IReadOnlyList<string> MissingFields, string CheckState, string? CheckReason = null,
    string? FeeVnd = null, string? DiscountVnd = null, string? QuotedTotalVnd = null,
    FeeSourceResponse? FeePolicy = null, long? QuoteRevision = null);
public record FeeSourceResponse(string PolicyCode, CartSourceResponse Source);

public record MessageResponse(
    Guid Id, 
    string Direction, 
    string SenderType, 
    string Content, 
    string ContentType, 
    DateTimeOffset SentAt, Guid ConversationId = default, long Sequence = 0, long Revision = 1,
    string DeliveryStatus = "received", string? ProviderMessageId = null, Guid? ClientRequestId = null, string? SenderDisplayName = null,
    PaymentImageResponse? Image = null, PharmaChat.Domain.Orders.PaymentInstructionSnapshot? Payment = null,
    PaymentPrerequisiteResponse? Prerequisite = null, Guid? OrderId = null);

public record PaymentImageResponse(Guid AssetId, string ContentType, string Sha256, int Width, int Height);
public record PaymentPrerequisiteResponse(Guid MessageId, string Reason);

public record ContactInfo(
    Guid Id, 
    string DisplayName, 
    string? Phone);

public record CustomerMemoryResponse(List<MemoryItem> Memories);

public record MemoryItem(string Type, string Content, decimal Confidence);

public record ChatErrorResponse(string Error);

// Webhook inbound result (includes conversation ID for downstream use)
public record InboundMessageResult(Guid ConversationId, Guid ContactId, MessageResponse Message);
