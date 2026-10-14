namespace PharmaChat.Api.Services;

public sealed class OutboundPublisher
{
    private readonly MetaService _meta;
    private readonly ILogger<OutboundPublisher> _logger;

    // MassTransit is disabled (v8+ needs a license — see Program.cs), so IPublishEndpoint
    // is not registered. Publishing into a queue that does not exist would silently drop
    // every outbound message, so send straight to the Graph API instead. The signature
    // stays identical to the queued path, which makes re-enabling MassTransit later a
    // constructor change only.
    public OutboundPublisher(MetaService meta, ILogger<OutboundPublisher> logger)
    {
        _meta = meta;
        _logger = logger;
    }

    public async Task SendAsync(OutboundMessage message, CancellationToken ct = default)
    {
        await _meta.SendMessageAsync(message.PageAccessToken, message.RecipientPsid, message.Text, ct);
        _logger.LogDebug("Sent outbound message to {Recipient}", message.RecipientPsid);
    }
}
