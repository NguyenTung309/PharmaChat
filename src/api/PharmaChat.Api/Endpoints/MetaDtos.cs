using System.Text.Json.Serialization;

namespace PharmaChat.Api.Endpoints;

// Admin DTOs
public sealed record MetaConfigRequest(string AppId, string AppSecret, string? ConfigurationId, string? RedirectUri);
public sealed record MetaStatusResponse(string Status, string? ConnectionId, string? ClientBusinessId, DateTimeOffset? ConnectedAt, DateTimeOffset? ExpiresAt, string? LastError, List<MetaPageDto> Pages);
public sealed record MetaPageDto(Guid Id, string ExternalId, string Name, bool IsDefault);
public sealed record MetaOAuthUrlResponse(string Url, string State);
public sealed record MetaCallbackRequest(string Code, string State);
public sealed record MetaCallbackResponse(string Status, string? ConnectionId, string? ClientBusinessId);
public sealed record MetaSyncResponse(int PageCount, List<MetaPageDto> Pages);
public sealed record MetaErrorResponse(string Error);

// Webhook DTOs
public sealed record MetaWebhookPayload(string Object, List<MetaWebhookEntry> Entry);
public sealed record MetaWebhookEntry(string Id, List<MetaMessagingEvent> Messaging, long Time, List<MetaFeedEvent>? Feed);
public sealed record MetaMessagingEvent(MetaWebhookUser Sender, MetaWebhookUser Recipient, long Timestamp, MetaWebhookMessage? Message, MetaWebhookPostback? Postback);
public sealed record MetaWebhookUser(string Id);

public sealed class MetaWebhookQuickReply
{
    [JsonPropertyName("payload")]
    public string Payload { get; set; } = string.Empty;
}

public sealed record MetaWebhookMessage(
    string Mid,
    string? Text,
    [property: JsonPropertyName("quick_reply")] MetaWebhookQuickReply? QuickReply,
    [property: JsonPropertyName("is_echo")] bool IsEcho = false);

public sealed record MetaWebhookPostback(string Payload, string? Mid = null);
public sealed record MetaFeedEvent(string Item, string Verb, MetaWebhookUser? From, string? Message, string? PostId);
