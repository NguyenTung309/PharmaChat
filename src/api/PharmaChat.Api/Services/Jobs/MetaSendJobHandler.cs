using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Jobs;

namespace PharmaChat.Api.Services.Jobs;

public sealed class MetaSendJobHandler(AppDbContext db, MetaService meta, DurableMessageService messages, IPaymentImageTransport? images = null) : IJobHandler
{
    public string Kind => "meta_send";
    public async Task HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct)
    {
        var conv = await db.Conversations.SingleAsync(c => c.Id == job.ConversationId, ct);
        var message = await db.Messages.SingleAsync(m => m.Id == job.MessageId && m.ConversationId == conv.Id, ct);
        Uri? imageUri = null;
        if (message.ContentType == "image")
        {
            var asset = await db.PaymentImageAssets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == message.PaymentImageId &&
                a.TenantId == job.TenantId && a.ConversationId == conv.Id, ct);
            if (asset is null) throw new JobFailureException("payment_image_unavailable", false, true);
            if (images is null) throw new JobFailureException("image_transport_unavailable", false, true);
            imageUri = await images.ResolveAsync(asset, ct);
            try { MetaService.ValidateImageUri(imageUri); }
            catch (ArgumentException) { throw new JobFailureException("image_transport_unavailable", false, true); }
        }
        else if (message.ContentType != "text") throw new JobFailureException("unsupported_message_type", false, true);
        if (string.IsNullOrWhiteSpace(conv.PageId) || string.IsNullOrWhiteSpace(conv.RecipientPsid))
            throw new JobFailureException("provider_unavailable", false, true);
        var page = await db.MetaAssets.SingleOrDefaultAsync(a => a.ExternalId == conv.PageId && a.IsActive && a.AssetType == "page", ct);
        if (page is null || string.IsNullOrEmpty(page.AccessTokenEnc)) throw new JobFailureException("provider_unavailable", false, true);
        string token;
        try { token = meta.DecryptToken(page.AccessTokenEnc); }
        catch (Exception) { throw new JobFailureException("provider_unavailable", false, true); }
        await messages.BeginDispatchAsync(job, ct);
        var timer = Stopwatch.StartNew();
        var outcome = imageUri is null ? await meta.SendMessageAsync(token, conv.RecipientPsid!, message.Content, ct)
            : await meta.SendImageAsync(token, conv.RecipientPsid!, imageUri, ct);
        MessageMetrics.Duration.Record(timer.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("stage", "meta"));
        if (outcome.Status == "sent") await messages.CommitSentAsync(job, outcome.ProviderMessageId!, ct);
        else throw new JobFailureException("provider_unavailable", outcome.Status == "retry", outcome.Status != "delivery_unknown", outcome.RetryAfter);
    }
}
