using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Integrations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static async Task QueueRaceChecks()
    {
        await using var db = Db();
        async Task Reset() { db.ChangeTracker.Clear(); await db.Database.ExecuteSqlRawAsync("UPDATE background_jobs SET status='succeeded',lease_until=NULL,lease_owner=NULL"); }
        await Reset();
        var pair = await Pair(db, "failed");
        var later = Message.Create(pair.Conversation.Id, Tenant, "out", "user", "Tin sau không bị tắc");
        db.Messages.Add(later); await db.SaveChangesAsync();
        var jobs = new SqlJobStore(db, TimeProvider.System); new OutboundPublisher(jobs).Enqueue(pair.Conversation, later); await db.SaveChangesAsync();
        Check((await jobs.ClaimAsync("worker", lane: "meta_send"))?.MessageId == later.Id, "Blocked image does not starve later text");

        await Reset(); pair = await Pair(db, "succeeded");
        await using var workerB = Db();
        var claimed = await Task.WhenAll(jobs.ClaimAsync("a", lane: "meta_send"), new SqlJobStore(workerB, TimeProvider.System).ClaimAsync("b", lane: "meta_send"));
        Check(claimed.Count(j => j?.Id == pair.Image.Id) == 1, "Two workers claim image once");
        var owned = claimed.Single(j => j is not null)!;
        var durable = new DurableMessageService(db, jobs, new JobWakeSignal(), TimeProvider.System);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET status='failed' WHERE id={pair.Text.Id}");
        try { await durable.BeginDispatchAsync(owned, default); throw new Exception("FAIL parent changed after claim"); }
        catch (JobFailureException ex) { Check(ex.OutcomeKnown && !ex.Retryable, "Locked prerequisite recheck rejects changed parent"); }
        db.ChangeTracker.Clear(); Check(!(await db.BackgroundJobs.SingleAsync(j => j.Id == owned.Id)).DispatchStarted, "Invalid dependency never begins dispatch");

        await Reset(); pair = await Pair(db, "succeeded"); owned = (await jobs.ClaimAsync("a", lane: "meta_send"))!;
        var graph = new GraphFake(200, "{\"message_id\":\"image-mid\"}");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Meta:EncryptionKey"] = "fixture-only-not-a-production-key" }).Build();
        var meta = new MetaService(db, graph, configuration, NullLogger<MetaService>.Instance);
        try { await new MetaSendJobHandler(db, meta, durable).HandleAsync(owned, new JobExecutionContext(jobs, owned), default); throw new Exception("FAIL missing transport"); }
        catch (JobFailureException ex) { Check(ex.Code == "image_transport_unavailable" && ex.OutcomeKnown && graph.Body is null, "Missing transport fails known before network"); }
        var conn = MetaConnection.Create(Tenant, "fixture-business", "fixture-user", meta.EncryptToken("fixture-token"), "[]");
        db.MetaConnections.Add(conn); await db.SaveChangesAsync();
        db.MetaAssets.Add(MetaAsset.CreatePage(Tenant, conn.Id, "fixture-page", "Fixture Page", meta.EncryptToken("fixture-token"))); await db.SaveChangesAsync();
        var asset = await db.PaymentImageAssets.SingleAsync(a => a.Id == pair.ImageMessage.PaymentImageId);
        var sha = asset.Sha256;
        var transport = new FixtureImageTransport();
        await new MetaSendJobHandler(db, meta, durable, transport).HandleAsync(owned, new JobExecutionContext(jobs, owned), default);
        db.ChangeTracker.Clear();
        Check((await db.Messages.SingleAsync(m => m.Id == pair.ImageMessage.Id)).DeliveryStatus == "sent" &&
            (await db.Messages.SingleAsync(m => m.Id == pair.TextMessage.Id)).DeliveryStatus == "sent", "Image sent independently with text unchanged");
        Check(transport.Hash == sha && graph.Body!.Contains("attachment"), "Dispatcher resolves exact frozen asset");
        var changed = await db.Messages.SingleAsync(m => m.Id == pair.TextMessage.Id);
        var parent = await db.BackgroundJobs.SingleAsync(j => j.Id == pair.Text.Id);
        var conversation = await db.Conversations.SingleAsync(c => c.Id == pair.Conversation.Id);
        new OutboundPublisher(jobs).Enqueue(conversation, changed); await db.SaveChangesAsync();
        Check(changed.DeliveryStatus == "sent", "Dedupe enqueue must preserve sent delivery");

        await Reset(); pair = await Pair(db, "succeeded"); owned = (await jobs.ClaimAsync("a", lane: "meta_send"))!;
        await durable.BeginDispatchAsync(owned, default);
        Check(await jobs.FailAsync(owned.Id, owned.Fence, "provider_unavailable", true), "Record ambiguous image outcome");
        db.ChangeTracker.Clear(); Check((await db.BackgroundJobs.SingleAsync(j => j.Id == owned.Id)).Status == "delivery_unknown", "Image ambiguity is terminal unknown");
        Check(await jobs.ClaimAsync("next", lane: "meta_send") is null, "Unknown image is not replayed");

        await Reset(); pair = await Pair(db, "succeeded"); owned = (await jobs.ClaimAsync("a", lane: "meta_send"))!;
        await durable.BeginDispatchAsync(owned, default);
        Check(await jobs.FailAsync(owned.Id, owned.Fence, "provider_unavailable", true, true), "Known image rejection may retry");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET next_run_at=DATEADD(second,-1,SYSDATETIMEOFFSET()) WHERE id={owned.Id}");
        var retry = await jobs.ClaimAsync("retry", lane: "meta_send");
        Check(retry?.Id == owned.Id && retry.Attempts == 2 && retry.MessageId == pair.ImageMessage.Id, "Retry claims only the same image");
        db.ChangeTracker.Clear();
        Check((await db.Messages.SingleAsync(m => m.Id == pair.TextMessage.Id)).DeliveryStatus == "sent", "Image retry does not resend sent text");

        await Reset(); pair = await Pair(db, "succeeded"); var another = await Pair(db, "succeeded");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET depends_on_job_id={another.Text.Id} WHERE id={pair.Image.Id}");
        var corruptClaim = await jobs.ClaimAsync("corrupt", lane: "meta_send");
        Check(corruptClaim?.Id != pair.Image.Id, "Cross-conversation dependency cannot claim");

        await Reset(); pair = await Pair(db, "succeeded"); owned = (await jobs.ClaimAsync("a", lane: "meta_send"))!;
        await new ConversationModeService(db, durable, TimeProvider.System).ChangeModeAsync(pair.Conversation.Id, "human", 0, Guid.NewGuid());
        try { await durable.BeginDispatchAsync(owned, default); throw new Exception("FAIL stale takeover fence"); }
        catch (JobLeaseLostException) { passed++; }
        db.ChangeTracker.Clear(); Check((await db.Messages.SingleAsync(m => m.Id == pair.ImageMessage.Id)).DeliveryStatus == "suppressed", "Takeover suppresses undispatched image");
    }
    private sealed class FixtureImageTransport : IPaymentImageTransport
    {
        public string? Hash { get; private set; }
        public Task<Uri> ResolveAsync(PaymentImageAsset asset, CancellationToken ct) { Hash = asset.Sha256; return Task.FromResult(new Uri("https://fixture.invalid/immutable.png")); }
    }
}
