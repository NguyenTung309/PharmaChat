using MassTransit;
using Microsoft.AspNetCore.SignalR;
using PharmaChat.Api.Hubs;

namespace PharmaChat.Api.Services;

public sealed class OutboundConsumer : IConsumer<OutboundMessage>
{
    private readonly MetaService _metaService;
    private readonly IHubContext<ChatHub> _hubContext;
    private readonly ILogger<OutboundConsumer> _logger;

    public OutboundConsumer(
        MetaService metaService,
        IHubContext<ChatHub> hubContext,
        ILogger<OutboundConsumer> logger)
    {
        _metaService = metaService;
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OutboundMessage> context)
    {
        var message = context.Message;

        try
        {
            var messageId = await _metaService.SendMessageAsync(
                message.PageAccessToken,
                message.RecipientPsid,
                message.Text,
                context.CancellationToken);

            if (messageId is not null)
            {
                _logger.LogInformation("Message sent to {Recipient}: messageId={MessageId}", message.RecipientPsid, messageId);
                return;
            }

            _logger.LogWarning("Client error for {Recipient}, not retrying", message.RecipientPsid);
            await NotifySendFailureAsync(message, "Loi gui tin nhan — vui long thu lai sau");
        }
        catch (MetaSendException ex) when (ex.StatusCode == 429 || ex.StatusCode >= 500)
        {
            _logger.LogWarning("Transient error for {Recipient}, retry via MassTransit", message.RecipientPsid);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error for {Recipient}", message.RecipientPsid);
            await NotifySendFailureAsync(message, "Loi gui tin nhan");
        }
    }

    private async Task NotifySendFailureAsync(OutboundMessage message, string errorMessage)
    {
        try
        {
            await _hubContext.Clients.Group($"tenant:{message.TenantId}").SendAsync("NotificationEvent", new
            {
                type = "send_error",
                conversationId = message.ConversationId,
                recipientPsid = message.RecipientPsid,
                message = errorMessage,
                severity = "error",
                timestamp = DateTimeOffset.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to broadcast send error notification for {Recipient}", message.RecipientPsid);
        }
    }
}
