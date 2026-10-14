namespace PharmaChat.Api.Services;

public sealed record OutboundMessage(
    Guid ConversationId,
    Guid TenantId,
    string PageId,
    string RecipientPsid,
    string Text,
    string PageAccessToken
);
