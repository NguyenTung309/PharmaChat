namespace PharmaChat.Api.Services;

public sealed record OutboundMessage(Guid MessageId, long ModeRevision = 0);
