using System.Text.Json;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Orders;

namespace PharmaChat.Api.Services;

public sealed class PaymentInstructionDelivery(AppDbContext db, SqlJobStore jobs)
{
    // Caller owns the fenced conversation transaction; there is no public instruction producer.
    public async Task<(Message Text, Message Image, BackgroundJob TextJob, BackgroundJob ImageJob)> StageAsync(
        Conversation conversation, PaymentInstructionSnapshot snapshot, byte[] png, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null || conversation.TenantId != db.ModelTenantId || conversation.ReplyMode != "ai" || !snapshot.IsValid())
            throw new ArgumentException("Invalid payment instruction transaction.");
        var asset = PaymentImageAsset.Create(conversation.TenantId, conversation.Id, png);
        var textContent = $"Ngân hàng: {snapshot.BankName}\nSố tài khoản: {snapshot.AccountNumber}\nChủ tài khoản: {snapshot.AccountName}\nSố tiền: {snapshot.AmountVnd} VND\nNội dung chuyển khoản: {snapshot.TransferDescription}";
        if (textContent.Length > 2000) throw new ArgumentException("Payment instruction too long.");
        var metadata = JsonSerializer.Serialize(new { payment = snapshot }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var text = Message.Create(conversation.Id, conversation.TenantId, "out", "agent", textContent); text.SetMetadata(metadata);
        db.PaymentImageAssets.Add(asset); db.Messages.Add(text);
        await db.SaveChangesAsync(ct);
        var image = Message.Create(conversation.Id, conversation.TenantId, "out", "agent", "Ảnh thanh toán", "image");
        image.SetMetadata(metadata); image.SetPaymentImage(asset.Id); db.Messages.Add(image);
        await db.SaveChangesAsync(ct);
        var publisher = new OutboundPublisher(jobs);
        var textJob = publisher.Enqueue(conversation, text);
        var imageJob = publisher.Enqueue(conversation, image, textJob);
        conversation.SetLastMessage(image.SentAt); conversation.AdvanceRevision();
        db.ChatEvents.Add(new ChatEvent { TenantId = conversation.TenantId, ConversationId = conversation.Id,
            Revision = conversation.Revision, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        return (text, image, textJob, imageJob);
    }
}

// VietQR integration must supply an approved transport. Production has no fixture/public URL fallback.
public interface IPaymentImageTransport
{
    Task<Uri> ResolveAsync(PaymentImageAsset asset, CancellationToken ct);
}
