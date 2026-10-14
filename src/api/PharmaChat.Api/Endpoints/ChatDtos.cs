namespace PharmaChat.Api.Endpoints;

// Request DTOs
public record SendMessageRequest(string Content);
public record AssignConversationRequest(Guid? SaleId);

// Response DTOs
public record ConversationResponse(
    Guid Id, 
    string Platform, 
    ContactInfo Contact, 
    MessageResponse? LastMessage, 
    string Status, 
    Guid? AssignedTo, 
    DateTimeOffset LastMessageAt);

public record ConversationDetailResponse(
    Guid Id, 
    string Platform, 
    ContactInfo Contact, 
    List<MessageResponse> Messages, 
    CustomerMemoryResponse? Memory);

public record MessageResponse(
    Guid Id, 
    string Direction, 
    string SenderType, 
    string Content, 
    string ContentType, 
    DateTimeOffset SentAt);

public record ContactInfo(
    Guid Id, 
    string DisplayName, 
    string? Phone);

public record CustomerMemoryResponse(List<MemoryItem> Memories);

public record MemoryItem(string Type, string Content, decimal Confidence);

public record ChatErrorResponse(string Error);

// Webhook inbound result (includes conversation ID for downstream use)
public record InboundMessageResult(Guid ConversationId, Guid ContactId, MessageResponse Message);
