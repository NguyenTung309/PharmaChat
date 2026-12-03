using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static async Task StagingChecks()
    {
        Reject(() => PaymentImageAsset.Create(Tenant, Guid.NewGuid(), Png(true)), "Valid-CRC PNG with invalid zlib rejected consistently");
        Check(Snapshot.IsValid(), "Valid server instruction snapshot");
        foreach (var value in new[] { "0", "-1", "1.5", "0320000", "9223372036854775808", "٣٢٠٠٠٠" })
            Check(!(Snapshot with { AmountVnd = value }).IsValid(), "Invalid VND rejected: " + value);
        Check(!(Snapshot with { TransferDescription = "another-code" }).IsValid(), "Transfer description must equal order code");
        await using var db = Db();
        var conv = Conversation.Create(Tenant, "messenger", Guid.NewGuid().ToString()); db.Conversations.Add(conv); await db.SaveChangesAsync();
        var service = new PaymentInstructionDelivery(db, new SqlJobStore(db, TimeProvider.System));
        try { await service.StageAsync(conv, Snapshot, Png()); throw new Exception("FAIL staging without transaction"); } catch (ArgumentException) { passed++; }
        Guid textId = Guid.Empty, imageId = Guid.Empty;
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var staged = await service.StageAsync(conv, Snapshot, Png()); textId = staged.Text.Id; imageId = staged.Image.Id;
            Check(staged.Text.Sequence < staged.Image.Sequence && staged.ImageJob.DependsOnJobId == staged.TextJob.Id, "Atomic pair has correct sequence/dependency");
            await tx.RollbackAsync();
        });
        db.ChangeTracker.Clear();
        Check(!await db.Messages.AnyAsync(m => m.Id == textId || m.Id == imageId) && !await db.PaymentImageAssets.AnyAsync(a => a.ConversationId == conv.Id), "Caller rollback removes both messages/assets/jobs");
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(); var current = await db.Conversations.SingleAsync(c => c.Id == conv.Id);
            var staged = await service.StageAsync(current, Snapshot, Png()); textId = staged.Text.Id; imageId = staged.Image.Id; await tx.CommitAsync();
        });
        db.ChangeTracker.Clear();
        var detail = (await new ChatService(db).GetConversationDetailAsync(conv.Id))!;
        Check(detail.Messages.Count == 2 && detail.Messages.All(m => m.Payment == Snapshot) && detail.Messages[1].Image is not null, "Both typed messages share frozen snapshot");
        Check(detail.Messages[1].Prerequisite?.Reason == "awaiting_text", "Image pending prerequisite projected");
        var bank = new BankSettings { TenantId = Tenant, BankBin = "970001", BankName = "Ngân hàng mới", AccountNumber = "00999999", AccountName = "TEN MOI", UpdatedAt = DateTimeOffset.UtcNow };
        db.BankSettings.Add(bank); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        Check((await new ChatService(db).GetConversationDetailAsync(conv.Id))!.Messages.All(m => m.Payment == Snapshot), "Bank changes do not rewrite instructions");
        var inbound = Message.Create(conv.Id, Tenant, "in", "contact", "Tin tiếp theo"); db.Messages.Add(inbound); await db.SaveChangesAsync();
        var history = await new ConversationHistoryReader(db).ReadAsync(conv.Id, inbound.Id);
        Check(history.Any(t => t.Content == "[Ảnh thanh toán]") && !history.Any(t => t.Content.Contains("blob:") || t.Content.Contains("data:image")), "Image history uses safe caption");
        var assetId = detail.Messages[1].Image!.AssetId;
        try { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE payment_image_assets SET width=1 WHERE id={assetId}"); throw new Exception("FAIL mutable payment image"); }
        catch (SqlException ex) when (ex.Number == 51000) { passed++; }
        var foreign = Conversation.Create(Tenant, "messenger", Guid.NewGuid().ToString()); db.Conversations.Add(foreign); await db.SaveChangesAsync();
        var wrong = Message.Create(foreign.Id, Tenant, "out", "agent", "invalid", "image"); wrong.SetPaymentImage(assetId); db.Messages.Add(wrong);
        try { await db.SaveChangesAsync(); throw new Exception("FAIL foreign conversation asset FK"); } catch (DbUpdateException) { passed++; db.ChangeTracker.Clear(); }
    }
}
