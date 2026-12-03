using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Integrations;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Audit;
using PharmaChat.Domain.Compliance;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Domain.Notifications;

namespace PharmaChat.Api.Services;

public sealed class DurableMessageService(AppDbContext db, SqlJobStore jobs, JobWakeSignal wake, TimeProvider clock)
{
    public void Wake() => wake.Pulse();
    public async Task<InboundMessageResult> ReceiveAsync(Guid tenant, string page, string sender, string mid, string text, CancellationToken ct = default)
    {
        if (tenant == Guid.Empty || string.IsNullOrWhiteSpace(page) || page.Length > 128 ||
            string.IsNullOrWhiteSpace(sender) || sender.Length > 128 || string.IsNullOrWhiteSpace(mid) || mid.Length > 256 ||
            string.IsNullOrWhiteSpace(text) || text.Length > 20000) throw new ArgumentException("Invalid inbound message.");
        var result = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Serialize receipt and identity creation, including simultaneous first messages.
            await LockAsync($"receipt:{tenant}:{page}:{sender}", ct);
            var previous = await db.InboundEvents.SingleOrDefaultAsync(e => e.TenantId == tenant && e.PageId == page && e.ProviderMessageId == mid, ct);
            if (previous is not null)
            {
                var saved = await db.Messages.SingleAsync(m => m.Id == previous.MessageId, ct);
                var existing = await db.Conversations.SingleAsync(c => c.Id == previous.ConversationId, ct);
                await transaction.CommitAsync(ct);
                return new InboundMessageResult(existing.Id, existing.ContactId!.Value, ChatService.ToMessageResponse(saved));
            }
            var thread = $"{page}:{sender}";
            var conv = await db.Conversations.SingleOrDefaultAsync(c => c.TenantId == tenant && c.PageId == page && c.RecipientPsid == sender, ct);
            if (conv is null)
            {
                var contact = Contact.Create(tenant, sender, externalId: thread);
                db.Contacts.Add(contact);
                conv = Conversation.Create(tenant, "messenger", thread, contact.Id);
                conv.SetMessengerIdentity(page, sender);
                db.Conversations.Add(conv);
            }
            var message = Message.Create(conv.Id, tenant, "in", "contact", text);
            await LockConversationAsync(conv.Id, ct);
            if (db.Entry(conv).State != EntityState.Added)
                await db.Entry(conv).ReloadAsync(ct);
            db.Messages.Add(message);
            conv.SetLastMessage(message.SentAt);
            conv.AdvanceRevision();
            await db.SaveChangesAsync(ct); // SQL assigns the receipt sequence inside this transaction.
            db.InboundEvents.Add(new InboundEvent { TenantId = tenant, PageId = page, ProviderMessageId = mid,
                ConversationId = conv.Id, MessageId = message.Id, CreatedAt = clock.GetUtcNow() });
            if (conv.ReplyMode == "ai")
            {
                var job = jobs.Enqueue(tenant, "agent_turn", message.Id.ToString(), JsonSerializer.Serialize(new { messageId = message.Id, modeRevision = conv.ModeRevision }));
                job.ConversationId = conv.Id; job.MessageId = message.Id; job.Sequence = message.Sequence;
                AddAudit(tenant, null, "message.received", message.Id, job.CorrelationId);
            }
            else
            {
                Notify(conv, "human-inbound:" + message.Id, "Khách hàng vừa nhắn tin", "Hội thoại đang được nhân viên tiếp quản.");
                AddAudit(tenant, null, "message.received", message.Id, message.Id);
            }
            AddEvent(conv);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new InboundMessageResult(conv.Id, conv.ContactId!.Value, ChatService.ToMessageResponse(message));
        });
        wake.Pulse();
        return result;
    }

    public async Task<MessageResponse?> QueueHumanAsync(Guid conversationId, string text, Guid actor, Guid requestId, CancellationToken ct = default, long? expectedModeRevision = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2000 || requestId == Guid.Empty) throw new ArgumentException("Invalid reply.");
        var response = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockConversationAsync(conversationId, ct);
            var conv = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId, ct);
            if (conv is null) return null;
            var previous = await db.Messages.SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.ClientRequestId == requestId, ct);
            if (previous is not null)
            {
                if (previous.Content != text) throw new ArgumentException("Request ID already used.");
                return ChatService.ToMessageResponse(previous);
            }
            if (conv.ReplyMode != "human") throw new ConversationModeConflictException("takeover_required");
            if (expectedModeRevision.HasValue && conv.ModeRevision != expectedModeRevision) throw new ConversationModeConflictException("mode_changed");
            var message = Message.Create(conv.Id, conv.TenantId, "out", "user", text);
            message.SetClientRequest(requestId);
            message.SetMetadata(JsonSerializer.Serialize(new { senderDisplayName = await db.Users.Where(u => u.Id == actor).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) }));
            db.Messages.Add(message);
            await db.SaveChangesAsync(ct);
            new OutboundPublisher(jobs).Enqueue(conv, message);
            conv.SetLastMessage(message.SentAt); conv.AdvanceRevision(); AddEvent(conv);
            AddAudit(conv.TenantId, actor, "message.queued", message.Id, requestId);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ChatService.ToMessageResponse(message);
        });
        wake.Pulse();
        return response;
    }

    public Task CommitAgentAsync(BackgroundJob job, ChatAgentReply originalReply, CancellationToken ct) => ExecuteFencedAsync(job, async conv =>
    {
        var inbound = await db.Messages.SingleAsync(m => m.Id == job.MessageId, ct);
        var checkout = originalReply.SalesAction?.Kind == SalesActionKind.RequestCheckout;
        var outcome = await new Sales.SalesActionProcessor(db).ProcessAsync(job, inbound, originalReply, ct);
        var reply = outcome.Reply;
        if (outcome.Replayed) return;
        if (outcome.Validation is not null)
        {
            try { await new Orders.OrderService(db).CheckoutAsync(conv.Id, outcome.Validation, ct); return; }
            catch (Orders.OrderValidationException ex) {
                reply = reply with { Text = Sales.SalesActionProcessor.WaitText, Blocked = true, Escalate = true, BlockReason = ex.Message, SalesAction = null };
            }
        }
        var message = Message.Create(conv.Id, job.TenantId, "out", "agent", reply.Text);
        message.SetReplyTo(inbound.Sequence);
        message.SetMetadata(JsonSerializer.Serialize(new { reply.Intent, reply.Blocked, reply.BlockReason, reply.Escalate,
            reply.InputTokens, reply.OutputTokens, reply.UsdCost, reply.LatencyMs, reply.Citations }));
        db.Messages.Add(message);
        await db.SaveChangesAsync(ct);
        if (outcome.Quote is not null) outcome.Quote.QuoteMessageId = message.Id;
        new OutboundPublisher(jobs).Enqueue(conv, message);
        conv.SetLastMessage(message.SentAt);
        if (reply.Blocked || reply.Escalate)
        {
            Notify(conv, checkout ? $"sales:{inbound.Id}:0:{reply.BlockReason}" : "escalation:" + job.Id, "Cần nhân viên kiểm tra thông tin",
                "Huyền đang chờ kiểm tra thông tin. Lý do: " + (reply.BlockReason switch {
                    "cost_cap_exceeded" => "Giới hạn chi phí", "exception" => "Dịch vụ tư vấn tạm gián đoạn",
                    "no_evidence" => "Cần đối chiếu nguồn tri thức", "RX_BLOCKED" => "Yêu cầu thuốc kê đơn",
                    "SEVERITY_ESCALATED" => "Triệu chứng cần bác sĩ hỗ trợ",
                    "stock_unavailable" => "Nguồn hiện tại không đủ tồn cho số lượng khách chọn",
                    "fee_policy_unavailable" or "invalid_fee_policy" => "Chưa có chính sách phí và giảm giá rõ ràng",
                    "product_missing_or_duplicate" => "Nguồn sản phẩm thiếu hoặc trùng mã",
                    "evidence_unavailable" or "invalid_evidence" or "source_changed" => "Cần kiểm tra lại nguồn đang áp dụng",
                    "cart_revision_conflict" => "Giỏ đã thay đổi trong lúc tư vấn",
                    "needs_customer_info" => "Còn thiếu thông tin nhận hàng",
                    "checkout_intent_unclear" => "Khách chưa xác nhận rõ yêu cầu thanh toán",
                    "invalid_cart_total" or "quote_too_large" => "Cần kiểm tra số tiền hoặc nội dung giỏ",
                    _ => "Cần kiểm tra nội dung tư vấn" }), job.Id);
            db.ComplianceLogs.Add(ComplianceLog.Create(job.TenantId, conv.Id,
                reply.BlockReason is "RX_BLOCKED" or "SEVERITY_ESCALATED" or "CURE_CLAIM_BLOCKED" ? reply.BlockReason : "AGENT_ESCALATED",
                reply.Escalate ? "escalate" : "block", inbound.Id));
        }
        if (conv.ContactId.HasValue)
            db.ContactMemories.Add(ContactMemory.Create(job.TenantId, conv.ContactId.Value, "conversation",
                $"KH: {inbound.Content} | AI: {reply.Text}"));
    }, complete: true, ct);

    public Task BeginDispatchAsync(BackgroundJob job, CancellationToken ct) => ExecuteFencedAsync(job, async conv =>
    {
        var message = await db.Messages.SingleAsync(m => m.Id == job.MessageId, ct);
        var stored = await db.BackgroundJobs.SingleAsync(j => j.Id == job.Id, ct);
        if (stored.MessageId != message.Id || stored.ConversationId != conv.Id || stored.Sequence != message.Sequence ||
            stored.Kind != "meta_send" || message.ConversationId != conv.Id ||
            (message.ContentType == "image") != stored.DependsOnJobId.HasValue || message.ContentType is not ("text" or "image"))
            throw new JobFailureException("invalid_payment_dependency", false, true);
        if (stored.DependsOnJobId.HasValue && !await (from parent in db.BackgroundJobs
            join text in db.Messages on parent.MessageId equals text.Id
            where parent.Id == stored.DependsOnJobId && parent.TenantId == conv.TenantId && text.TenantId == conv.TenantId &&
                parent.ConversationId == conv.Id && text.ConversationId == conv.Id && parent.Kind == "meta_send" &&
                parent.Sequence < stored.Sequence && parent.Sequence == text.Sequence && parent.DependsOnJobId == null &&
                parent.Status == "succeeded" && text.DeliveryStatus == "sent" && text.ContentType == "text"
            select parent.Id).AnyAsync(ct)) throw new JobFailureException("invalid_payment_dependency", false, true);
        message.SetDelivery("sending");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET dispatch_started=1 WHERE id={job.Id} AND fence={job.Fence}", ct);
    }, complete: false, ct);

    public Task CommitSentAsync(BackgroundJob job, string providerId, CancellationToken ct) => ExecuteFencedAsync(job, async conv =>
    {
        var message = await db.Messages.SingleAsync(m => m.Id == job.MessageId, ct);
        message.SetDelivery("sent", providerId);
        var cart = await db.ConversationCarts.SingleOrDefaultAsync(c => c.ConversationId == conv.Id && c.QuoteMessageId == message.Id, ct);
        if (cart is not null && conv.ReplyMode == "ai" && cart.QuoteModeRevision == conv.ModeRevision && cart.QuoteCartRevision == cart.Revision && cart.QuoteFingerprint is not null)
            cart.QuoteSentInboundFloor = await db.Messages.Where(m => m.ConversationId == conv.Id && m.Direction == "in").MaxAsync(m => (long?)m.Sequence, ct) ?? 0;
    }, complete: true, ct);

    private async Task ExecuteFencedAsync(BackgroundJob job, Func<Conversation, Task> action, bool complete, CancellationToken ct)
    {
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var now = clock.GetUtcNow();
            // Same lock order as takeover: conversation first, then job row.
            await LockConversationAsync(job.ConversationId!.Value, ct);
            // This write holds the job row lock through the business commit; stale owners cannot mutate data.
            var locked = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET updated_at={now} WHERE id={job.Id} AND tenant_id={job.TenantId} AND fence={job.Fence} AND status='running' AND lease_until>{now}", ct);
            if (locked != 1) throw new JobLeaseLostException();
            var conv = await db.Conversations.SingleAsync(c => c.Id == job.ConversationId && c.TenantId == job.TenantId, ct);
            if (job.Kind == "agent_turn" || (job.Kind == "meta_send" && !complete &&
                await db.Messages.AnyAsync(m => m.Id == job.MessageId && m.SenderType == "agent", ct)))
            {
                if (!IsCurrentAiTurn(conv, job)) throw new JobLeaseLostException();
            }
            await action(conv);
            conv.AdvanceRevision(); AddEvent(conv);
            if (complete)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE background_jobs SET status='succeeded',lease_until=NULL,lease_owner=NULL,error_code=NULL WHERE id={job.Id} AND fence={job.Fence}", ct);
                AddAudit(job.TenantId, null, "job.succeeded", job.Id, job.CorrelationId);
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        });
        wake.Pulse();
    }

    private void AddAudit(Guid tenant, Guid? actor, string action, Guid target, Guid correlation) => db.AuditLogs.Add(new AuditLog
    { Id = Guid.NewGuid(), TenantId = tenant, ActorId = actor, ActorType = actor.HasValue ? "user" : "system",
        Action = action, TargetId = target, CorrelationId = correlation, CreatedAt = clock.GetUtcNow() });

    public void AddEvent(Conversation conv) => db.ChatEvents.Add(new ChatEvent { TenantId = conv.TenantId,
        ConversationId = conv.Id, Revision = conv.Revision, CreatedAt = clock.GetUtcNow() });

    public static bool IsCurrentAiTurn(Conversation conv, BackgroundJob job)
    {
        using var payload = JsonDocument.Parse(job.PayloadJson);
        var revision = payload.RootElement.TryGetProperty("modeRevision", out var value) || payload.RootElement.TryGetProperty("ModeRevision", out value) ? value.GetInt64() : 0;
        return conv.ReplyMode == "ai" && conv.ModeRevision == revision;
    }

    private void Notify(Conversation conv, string key, string title, string body, Guid? jobId = null)
    {
        if (db.Notifications.Local.Any(n => n.EventKey == key && n.TenantId == conv.TenantId) ||
            db.Notifications.Any(n => n.EventKey == key && n.TenantId == conv.TenantId)) return;
        db.Notifications.Add(new Notification {
        Id = Guid.NewGuid(), TenantId = conv.TenantId, ConversationId = conv.Id, EventKey = key,
        Title = title, Body = body, JobId = jobId, CreatedAt = clock.GetUtcNow() });
    }

    public async Task LockAsync(string resource, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @result<0 THROW 51000,'Conversation busy',1;", ct);
    }

    public async Task LockConversationAsync(Guid id, CancellationToken ct)
    {
        await LockAsync($"conversation:{id}", ct);
        // Hold the SQL row lock too: job recovery updates revisions without taking the application lock.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE conversations SET revision=revision WHERE id={id} AND tenant_id={db.ModelTenantId}", ct);
    }
}
