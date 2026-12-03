using System.IO.Compression;
using System.Buffers.Binary;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Orders;
using PharmaChat.Domain.Tenants;

internal static partial class PaymentChecks
{
    private static string connection = "";
    private static AppDbContext Db(Guid? tenant = null, Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor? interceptor = null)
    {
        var accessor = new TenantAccessor(); accessor.Set(tenant ?? Tenant);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure());
        if (interceptor is not null) options.AddInterceptors(interceptor);
        return new(options.Options, accessor);
    }
    private static async Task SqlChecks()
    {
        var supplied = Environment.GetEnvironmentVariable("PHARMACHAT_T10B_CONNECTION");
        if (string.IsNullOrEmpty(supplied)) throw new Exception("Set PHARMACHAT_T10B_CONNECTION to the disposable fixture SQL.");
        var builder = new SqlConnectionStringBuilder(supplied);
        if (builder.DataSource != "127.0.0.1,14439" || !builder.InitialCatalog.StartsWith("pharmachat_t10b_")) throw new Exception("Refusing non-fixture SQL.");
        builder.InitialCatalog = "pharmachat_t10b_" + Guid.NewGuid().ToString("N"); connection = builder.ConnectionString;
        await using var db = Db();
        await DatabaseMigrationRunner.MigrateAsync(db);
        await DatabaseMigrationRunner.MigrateAsync(db);
        db.Tenants.Add(PharmaChat.Domain.Tenants.Tenant.Create(Tenant, "payment-test", "Payment fixture"));
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO users(id,tenant_id,display_name,email,password_hash) VALUES({Guid.Parse("20000000-0000-0000-0000-000000000001")},{Tenant},N'Nhân viên thử nghiệm','fixture@example.invalid','fixture-not-a-login')");
        var png = Png();
        var asset = PaymentImageAsset.Create(Tenant, Guid.NewGuid(), png);
        Check(asset.Width == 2 && asset.Height == 2 && asset.Png.SequenceEqual(png), "PNG bytes and dimensions persist unchanged");
        Reject(() => PaymentImageAsset.Create(Tenant, Guid.NewGuid(), []), "Empty PNG rejected");
        Reject(() => PaymentImageAsset.Create(Tenant, Guid.NewGuid(), new byte[1048577]), "Oversize PNG rejected");
        var corrupt = png.ToArray(); corrupt[45] ^= 1;
        Reject(() => PaymentImageAsset.Create(Tenant, Guid.NewGuid(), corrupt), "Corrupt PNG rejected");
        foreach (var status in new[] { "failed", "delivery_unknown", "pending", "retry_wait", "running" })
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE background_jobs SET status='succeeded',lease_until=NULL,lease_owner=NULL");
            var pair = await Pair(db, status);
            var candidate = await new SqlJobStore(db, TimeProvider.System).ClaimAsync("worker-a", lane: "meta_send");
            Check(candidate?.Id != pair.Image.Id, $"{status} text leaves image at zero attempts");
            db.ChangeTracker.Clear();
            Check((await db.BackgroundJobs.SingleAsync(j => j.Id == pair.Image.Id)).Attempts == 0, "Blocked image is not claimed");
        }
        await ProjectionChecks((await db.Conversations.FirstAsync()).Id);
        await QueueRaceChecks();
        await StagingChecks();
    }

    private static async Task<(Conversation Conversation, Message TextMessage, Message ImageMessage, BackgroundJob Text, BackgroundJob Image)> Pair(AppDbContext db, string status = "pending")
    {
        var conv = Conversation.Create(Tenant, "messenger", Guid.NewGuid().ToString("N"));
        conv.SetMessengerIdentity("fixture-page", "fixture-recipient-" + conv.Id);
        var asset = PaymentImageAsset.Create(Tenant, conv.Id, Png());
        var text = Message.Create(conv.Id, Tenant, "out", "agent", "Thanh toán fixture");
        var image = Message.Create(conv.Id, Tenant, "out", "agent", "Ảnh thanh toán", "image"); image.SetPaymentImage(asset.Id);
        db.Conversations.Add(conv); db.PaymentImageAssets.Add(asset); db.Messages.AddRange(text, image);
        await db.SaveChangesAsync();
        var jobs = new SqlJobStore(db, TimeProvider.System);
        var publisher = new OutboundPublisher(jobs); var textJob = publisher.Enqueue(conv, text); publisher.Enqueue(conv, image, textJob);
        var parent = db.BackgroundJobs.Local.Single(j => j.MessageId == text.Id);
        var child = db.BackgroundJobs.Local.Single(j => j.MessageId == image.Id); child.DependsOnJobId = parent.Id;
        parent.Status = status;
        if (status == "running") { parent.LeaseUntil = DateTimeOffset.UtcNow.AddMinutes(1); parent.LeaseOwner = "other-worker"; }
        if (status is "retry_wait" or "pending") parent.NextRunAt = DateTimeOffset.UtcNow.AddHours(1);
        text.SetDelivery(status == "succeeded" ? "sent" : status);
        await db.SaveChangesAsync();
        return (conv, text, image, parent, child);
    }

    private static byte[] Png(bool invalidData = false)
    {
        using var png = new MemoryStream(); png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string name, byte[] bytes)
        {
            var type = System.Text.Encoding.ASCII.GetBytes(name);
            var size = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(size, bytes.Length); png.Write(size); png.Write(type); png.Write(bytes);
            uint crc = 0xffffffff;
            foreach (var value in type.Concat(bytes)) { crc ^= value; for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0); }
            BinaryPrimitives.WriteUInt32BigEndian(size, ~crc); png.Write(size);
        }
        var header = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header, 2); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 2); header[8] = 8; header[9] = 6;
        Chunk("IHDR", header);
        using var compressed = new MemoryStream();
        using (var zip = new ZLibStream(compressed, CompressionLevel.Optimal, true)) zip.Write(new byte[] { 0, 0, 160, 120, 255, 255, 255, 255, 255, 0, 255, 255, 255, 255, 0, 160, 120, 255 });
        Chunk("IDAT", invalidData ? new byte[] { 1, 2, 3, 4 } : compressed.ToArray()); Chunk("IEND", []); return png.ToArray();
    }
}
