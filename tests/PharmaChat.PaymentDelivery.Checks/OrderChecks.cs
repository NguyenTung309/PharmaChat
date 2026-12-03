using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Domain.Orders;
using PharmaChat.Infrastructure.Rag;
using PharmaChat.Infrastructure.Kb;

internal static partial class PaymentChecks
{
    private static async Task OrderChecks()
    {
        await using var db = Db();
        var tables = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sys.tables WHERE name IN ('orders','order_items','order_events')").SingleAsync();
        Check(tables == 3, "C/D durable orders/items/events schema exists after upgrade");
        Check(OrderCode.Encode(new byte[16]) == "PC00000000000000000000000000" && OrderCode.Encode(Enumerable.Repeat((byte)255,16).ToArray()) == "PC7ZZZZZZZZZZZZZZZZZZZZZZZZZ", "ULID 128-bit boundary vectors");
        var body = "| product_code | name | unit | price_vnd | stock_quantity |\n| --- | --- | --- | --- | --- |\n| CD01 | Sản phẩm thử nghiệm | hộp | 150000 | 100 |\n\n| policy_code | applies_to | fee_vnd | discount_vnd |\n| --- | --- | --- | --- |\n| SHIP | all | 20000 | 0 |";
        var module = KbModule.Create(Tenant, "CD", "CD fixture"); db.KbModules.Add(module); await db.SaveChangesAsync();
        var version = KbVersion.Create(module.Id, 1, body); version.Deploy(); db.KbVersions.Add(version); await db.SaveChangesAsync();
        module.ActivateVersion(version.Id); await db.SaveChangesAsync();
        var generation = Guid.NewGuid(); var hash = EmbeddingIdentity.Hash(body);
        var chunks = KbDeployService.ChunkContent(body).ToArray(); var hashes = JsonSerializer.Serialize(chunks.Select(EmbeddingIdentity.Hash));
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO embedding_generations(tenant_id,generation_id,profile_id,collection_name,dimension,config_revision,source_hash,operation_id) VALUES({Tenant},{generation},'fixture',{'c'+generation.ToString("N")},3,'fixture',{hash},{Guid.NewGuid()}); INSERT INTO embedding_active(tenant_id,generation_id) VALUES({Tenant},{generation}); INSERT INTO embedding_manifests(tenant_id,generation_id,kb_version_id,module_code,content_hash,chunk_hashes) VALUES({Tenant},{generation},{version.Id},'CD',{hash},{hashes});");
        var evidence = new RagChunk(version.Id.ToString(), "CD", chunks[0], 1, Tenant, generation, 0, "cd-evidence");
        var conv = Conversation.Create(Tenant, "messenger", "cd-" + Guid.NewGuid()); conv.SetMessengerIdentity("fixture-page", "fixture-cd"); db.Conversations.Add(conv); await db.SaveChangesAsync();
        var first = await Turn(conv.Id, "thanh toán", new(SalesActionKind.RequestCheckout, Guid.Empty, 0, new("Khách CD", "0901234567", "Địa chỉ thử nghiệm"), [new("CD01", 2, evidence.EvidenceRef!)]), [evidence]);
        db.ChangeTracker.Clear();
        var cart = await db.ConversationCarts.SingleAsync(c => c.ConversationId == conv.Id);
        Check(cart.QuoteMessageId.HasValue && cart.QuoteFingerprint is not null, "Checkout first renders server quote");
        var quote = await db.Messages.SingleAsync(m => m.Id == cart.QuoteMessageId); quote.SetDelivery("sent"); cart.QuoteSentInboundFloor = first.Sequence; await db.SaveChangesAsync();
        await Turn(conv.Id, "đồng ý", new(SalesActionKind.RequestCheckout, Guid.Empty, cart.Revision, new(), [], cart.QuoteRevision, cart.QuoteFingerprint), [evidence]);
        db.ChangeTracker.Clear();
        var order = await db.Orders.SingleOrDefaultAsync(o => o.ConversationId == conv.Id);
        Check(order is not null, "Confirmed checkout creates durable order");
        Check(order!.TotalVnd == 320000 && order.PaymentStatus == "awaiting_payment", "Server total 2x150000 + 20000 = 320000 awaiting only");
        Check(await db.OrderItems.CountAsync(i => i.OrderId == order.Id) == 1 && await db.OrderEvents.CountAsync(e => e.OrderId == order.Id) == 1, "Order has frozen item and created event");
        var instruction = await db.Messages.SingleAsync(m => m.Id == order.InstructionMessageId);
        Check(instruction.Content.Contains(order.Code) && instruction.Content.Contains("CD01") && instruction.Content.Contains("320000") && instruction.PaymentImageId is null, "Bank text contains server code/items/amount and no fake QR");
        Check(await db.Messages.CountAsync(m => m.ConversationId == conv.Id && m.Direction == "out") == 2, "Quote plus one bank text; no generic extra reply");
        await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Turn(conv.Id, "đồng ý", new(SalesActionKind.RequestCheckout, Guid.Empty, cart.Revision, new(), [], cart.QuoteRevision, cart.QuoteFingerprint), [evidence])));
        Check(await db.Orders.CountAsync(o => o.ConversationId == conv.Id) == 1, "Two concurrent checkout workers reuse one logical order");
        var before = order.SnapshotJson;
        await db.Database.ExecuteSqlRawAsync("UPDATE bank_settings SET account_number='00888888'; DELETE FROM embedding_active");
        await Turn(conv.Id, "gửi QR", new(SalesActionKind.RequestCheckout, Guid.Empty, cart.Revision, new(), []), []);
        db.ChangeTracker.Clear();
        Check(await db.Orders.CountAsync(o => o.ConversationId == conv.Id) == 1 && (await db.Orders.SingleAsync(o => o.Id == order.Id)).SnapshotJson == before, "Repeat QR reuses original order before stale catalog/bank checks");
        Check(await db.Messages.CountAsync(m => m.ConversationId == conv.Id && m.Direction == "out") == 2, "Repeat request does not duplicate instruction jobs");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO embedding_active(tenant_id,generation_id) VALUES({Tenant},{generation})");
        await CheckoutFailureChecks(evidence);
        await PaymentReportSqlChecks(order, evidence);
        await ReviewRegressionChecks(evidence);
    }

    private static async Task<Guid> NewCheckout(Guid conversationId, int quantity, RagChunk evidence)
    {
        await using var db = Db();
        var revision = await db.ConversationCarts.Where(c => c.ConversationId == conversationId).Select(c => (long?)c.Revision).SingleOrDefaultAsync() ?? 0;
        var inbound = await Turn(conversationId, "thanh toán", new(SalesActionKind.RequestCheckout, Guid.Empty, revision, new("Khách CD", "0901234567", "Địa chỉ thử nghiệm"), [new("CD01", quantity, evidence.EvidenceRef!)]), [evidence]);
        db.ChangeTracker.Clear(); var cart = await db.ConversationCarts.SingleAsync(c => c.ConversationId == conversationId);
        var quote = await db.Messages.SingleAsync(m => m.Id == cart.QuoteMessageId); quote.SetDelivery("sent"); cart.QuoteSentInboundFloor = inbound.Sequence; await db.SaveChangesAsync();
        await Turn(conversationId, "đồng ý", new(SalesActionKind.RequestCheckout, Guid.Empty, cart.Revision, new(), [], cart.QuoteRevision, cart.QuoteFingerprint), [evidence]);
        return await db.Orders.Where(o => o.ConversationId == conversationId && o.CheckoutCartRevision == cart.Revision).Select(o => o.Id).SingleAsync();
    }

    private static async Task<Message> Turn(Guid conversationId, string text, SalesAction action, IReadOnlyList<RagChunk> citations, Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor? interceptor = null)
    {
        await using var db = Db(interceptor: interceptor);
        var conv = await db.Conversations.SingleAsync(c => c.Id == conversationId);
        var message = Message.Create(conversationId, Tenant, "in", "contact", text); db.Messages.Add(message); await db.SaveChangesAsync();
        var job = BackgroundJob.Create(Tenant, "agent_turn", message.Id.ToString(), JsonSerializer.Serialize(new { modeRevision = conv.ModeRevision }), DateTimeOffset.UtcNow);
        job.ConversationId = conversationId; job.MessageId = message.Id; job.Sequence = message.Sequence;
        job.Status = "running"; job.LeaseOwner = "cd-worker"; job.LeaseUntil = DateTimeOffset.UtcNow.AddMinutes(5); job.Fence = 1;
        db.BackgroundJobs.Add(job); await db.SaveChangesAsync();
        await new DurableMessageService(db, new SqlJobStore(db, TimeProvider.System), new JobWakeSignal(), TimeProvider.System)
            .CommitAgentAsync(job, new("model text", citations, 0, 0, 0, 0, "sales", false, null, SalesAction: action with { SourceMessageId = message.Id }), default);
        return message;
    }
}
