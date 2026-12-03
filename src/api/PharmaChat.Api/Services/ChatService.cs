using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Compliance;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;
using System.Text.Json;

namespace PharmaChat.Api.Services;

public sealed class ChatService
{
    private readonly AppDbContext _context;
    private readonly DurableMessageService? _durable;

    public ChatService(AppDbContext context, DurableMessageService? durable = null)
    {
        _context = context;
        _durable = durable;
    }

    public async Task<ConversationListPage> QueryConversationsAsync(string? search, string? replyMode, Guid? pageId, int page, int pageSize, Guid actor)
    {
        var query = _context.Conversations.AsNoTracking().Where(c => c.Platform == "messenger");
        if (pageId.HasValue)
        {
            var asset = await _context.MetaAssets.SingleOrDefaultAsync(a => a.Id == pageId && a.AssetType == "page" && a.IsActive);
            if (asset is null) throw new ArgumentException("Invalid page.");
            query = query.Where(c => c.PageId == asset.ExternalId);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => _context.Contacts.Any(contact => contact.Id == c.ContactId &&
                (contact.DisplayName.Contains(term) || (contact.Phone != null && contact.Phone.Contains(term)))));
        }
        var all = await query.CountAsync();
        var ai = await query.CountAsync(c => c.ReplyMode == "ai");
        if (replyMode is not null) query = query.Where(c => c.ReplyMode == replyMode);
        var total = await query.CountAsync();
        var ids = await query.OrderByDescending(c => c.LastMessageAt ?? c.CreatedAt).ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(c => c.Id).ToListAsync();
        var items = await GetConversationsAsync(ids, actor);
        return new(items, total, page, pageSize, new(all, ai, all - ai));
    }

    public async Task<IReadOnlyList<ConversationResponse>> GetConversationsAsync(List<Guid>? ids = null, Guid? actor = null)
    {
        var conversations = await _context.Conversations
            .Where(c => ids == null || ids.Contains(c.Id))
            .OrderByDescending(c => c.LastMessageAt)
            .ThenBy(c => c.Id)
            .ToListAsync();

        if (conversations.Count == 0)
            return Array.Empty<ConversationResponse>();

        var contactIds = conversations
            .Where(c => c.ContactId.HasValue)
            .Select(c => c.ContactId!.Value)
            .Distinct()
            .ToList();

        var contacts = contactIds.Count > 0
            ? await _context.Contacts
                .Where(c => contactIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id)
            : new Dictionary<Guid, Contact>();

        var convIds = conversations.Select(c => c.Id).ToList();
        var lastMessages = await _context.Messages
            .Where(m => convIds.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.OrderByDescending(m => m.Sequence).ThenByDescending(m => m.SentAt).First())
            .ToListAsync();
        var lastMsgDict = lastMessages.ToDictionary(m => m.ConversationId);
        var lastResponses = await ProjectMessagesAsync(lastMessages);
        var pages = await _context.MetaAssets.Where(a => a.AssetType == "page").ToListAsync();
        var attention = await _context.Notifications.Where(n =>
            !_context.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == actor))
            .Select(n => n.ConversationId ?? _context.BackgroundJobs.Where(j => j.Id == n.JobId).Select(j => j.ConversationId).FirstOrDefault()).ToListAsync();

        return conversations.Select(conv =>
        {
            Contact? contact = conv.ContactId.HasValue
                ? contacts.GetValueOrDefault(conv.ContactId.Value)
                : null;
            lastMsgDict.TryGetValue(conv.Id, out var lastMsg);
            return new ConversationResponse(
                conv.Id,
                conv.Platform,
                new ContactInfo(contact?.Id ?? Guid.Empty, contact?.DisplayName ?? "Unknown", contact?.Phone),
                lastMsg is not null ? lastResponses[lastMsg.Id] : null,
                conv.Status,
                null,
                conv.LastMessageAt ?? conv.CreatedAt, conv.Revision, conv.ReplyMode, conv.ModeRevision, conv.PageId,
                pages.FirstOrDefault(p => p.ExternalId == conv.PageId)?.Name, attention.Contains(conv.Id));
        }).ToList();
    }

    public async Task<ConversationDetailResponse?> GetConversationDetailAsync(Guid conversationId)
    {
        // The global tenant filter authorizes the detail lookup.
        var conv = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv is null)
            return null;

        // Sequential on purpose: DbContext is not thread-safe, and firing these as
        // parallel tasks on the same instance throws "A second operation was started
        // on this context instance". Four small indexed queries are not worth a
        // second connection.
        var contact = conv.ContactId.HasValue
            ? await _context.Contacts.FirstOrDefaultAsync(c => c.Id == conv.ContactId.Value)
            : null;

        // Newest 50, then reverse for chronological display
        var messages = (await _context.Messages
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.Sequence)
            .ThenByDescending(m => m.SentAt)
            .Take(50)
            .ToListAsync())
            .AsEnumerable()
            .Reverse()
            .ToList();

        var memories = conv.ContactId.HasValue
            ? await _context.ContactMemories
                .Where(m => m.ContactId == conv.ContactId.Value)
                .OrderByDescending(m => m.CreatedAt)
                .ToListAsync()
            : new List<ContactMemory>();

        var responses = await ProjectMessagesAsync(messages);
        var result = new ConversationDetailResponse(
            conv.Id,
            conv.Platform,
            new ContactInfo(contact?.Id ?? Guid.Empty, contact?.DisplayName ?? "Unknown", contact?.Phone),
            messages.Select(m => responses[m.Id]).ToList(),
            new CustomerMemoryResponse(memories.Select(m => new MemoryItem(m.MemoryType, m.Content, m.Confidence)).ToList()),
            conv.Revision, conv.ReplyMode == "ai" && await _context.BackgroundJobs.AnyAsync(j => j.ConversationId == conv.Id && j.Kind == "agent_turn" &&
                (j.Status == "pending" || j.Status == "running" || j.Status == "retry_wait")), conv.ReplyMode, conv.ModeRevision, conv.ModeChangedAt, conv.ModeChangedBy,
            await _context.MetaAssets.Where(p => p.AssetType == "page" && p.ExternalId == conv.PageId).Select(p => p.Name).FirstOrDefaultAsync(),
            await _context.Users.Where(u => u.Id == conv.ModeChangedBy).Select(u => u.DisplayName).FirstOrDefaultAsync(),
            await new Sales.CartService(_context).GetAsync(conv.Id),
            (await _context.Orders.AsNoTracking().Where(o => o.ConversationId == conv.Id).OrderByDescending(o => o.CreatedSequence).Take(20).ToListAsync())
                .Select(o => new OrderReferenceResponse(o.Id, o.Code, Orders.OrderService.Amount(o.TotalVnd), o.PaymentStatus)).ToArray());


        return result;
    }

    public async Task<Result<MessageResponse>> SendHumanReplyAsync(Guid conversationId, string content, Guid userId, Guid? clientRequestId = null, long? expectedModeRevision = null)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Length > 2000) return Result<MessageResponse>.Fail("Tin nhắn không hợp lệ");
        if (_durable is not null && _context.Database.IsRelational())
        {
            try
            {
                var queued = await _durable.QueueHumanAsync(conversationId, content, userId, clientRequestId ?? Guid.NewGuid(), expectedModeRevision: expectedModeRevision);
                return queued is null ? Result<MessageResponse>.Fail("Không tìm thấy hội thoại") : Result<MessageResponse>.Ok(queued);
            }
            catch (ArgumentException) { return Result<MessageResponse>.Fail("Yêu cầu gửi tin không hợp lệ"); }
            catch (ConversationModeConflictException ex) { return Result<MessageResponse>.Fail(ex.Message); }
        }
        var conv = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv is null)
            return Result<MessageResponse>.Fail("Khong tim thay cuoc tro chuyen");

        if (conv.ReplyMode != "human") return Result<MessageResponse>.Fail("takeover_required");
        if (expectedModeRevision.HasValue && conv.ModeRevision != expectedModeRevision) return Result<MessageResponse>.Fail("mode_changed");

        var message = Message.Create(
            conversationId,
            conv.TenantId,
            "out",
            "user",
            content);

        _context.Messages.Add(message);
        message.SetMetadata(JsonSerializer.Serialize(new { senderDisplayName = await _context.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync() }));
        conv.SetLastMessage(message.SentAt);
        conv.AdvanceRevision();
        _durable?.AddEvent(conv);
        await _context.SaveChangesAsync();
        _durable?.Wake();

        return Result<MessageResponse>.Ok(ToMessageResponse(message));
    }

    public async Task<Result<InboundMessageResult>> ReceiveInboundMessageAsync(
        Guid tenantId, string platform, string externalThreadId, string senderId, string content)
    {
        Conversation? conv = null;

        var existing = await _context.Conversations
            .FirstOrDefaultAsync(c =>
                c.TenantId == tenantId &&
                c.Platform == platform &&
                c.ExternalThreadId == externalThreadId);

        if (existing is not null)
        {
            conv = existing;
        }
        else
        {
            conv = Conversation.Create(tenantId, platform, externalThreadId);
            _context.Conversations.Add(conv);
        }

        var contact = await GetOrCreateContactAsync(tenantId, senderId);
        if (conv.ContactId is null)
            conv.SetContact(contact.Id);

        var message = Message.Create(
            conv.Id,
            tenantId,
            "in",
            "contact",
            content);

        _context.Messages.Add(message);
        conv.SetLastMessage(message.SentAt);
        conv.AdvanceRevision();
        _durable?.AddEvent(conv);
        await _context.SaveChangesAsync();
        _durable?.Wake();

        return Result<InboundMessageResult>.Ok(
            new InboundMessageResult(conv.Id, contact.Id, ToMessageResponse(message)));
    }

    /// <summary>
    /// Finds or creates a Contact keyed by the platform-scoped external user id
    /// (e.g. Messenger PSID). The global tenant query filter scopes the lookup
    /// to the current tenant.
    /// </summary>
    public async Task<Contact> GetOrCreateContactAsync(Guid tenantId, string externalId)
    {
        var existing = await _context.Contacts
            .FirstOrDefaultAsync(c => c.ExternalId == externalId);

        if (existing is not null)
            return existing;

        var contact = Contact.Create(tenantId, displayName: externalId, externalId: externalId);

        _context.Contacts.Add(contact);
        await _context.SaveChangesAsync();
        return contact;
    }

    public async Task<Result<MessageResponse>> SendAiReplyAsync(Guid conversationId, string content)
    {
        var conv = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv is null)
            return Result<MessageResponse>.Fail("Khong tim thay cuoc tro chuyen");

        var message = Message.Create(
            conversationId,
            conv.TenantId,
            "out",
            "agent",
            content);

        _context.Messages.Add(message);
        conv.SetLastMessage(message.SentAt);
        await _context.SaveChangesAsync();

        return Result<MessageResponse>.Ok(ToMessageResponse(message));
    }

    // --- Contact Memory ---

    public async Task SaveContactMemoryAsync(Guid tenantId, Guid contactId, string memoryType, string content, decimal confidence = 1.0m)
    {
        // Deduplicate: skip if same type + content exists
        var exists = await _context.ContactMemories
            .AnyAsync(m =>
                m.ContactId == contactId &&
                m.MemoryType == memoryType &&
                m.Content == content);

        if (exists) return;

        var memory = ContactMemory.Create(tenantId, contactId, memoryType, content);
        memory.UpdateContent(content, confidence);
        _context.ContactMemories.Add(memory);
        await _context.SaveChangesAsync();
    }

    /// <summary>
    /// Loads recent memory facts for a contact (SQL-backed, ordered newest first).
    /// Returned strings are the raw content of each memory row.
    /// </summary>
    public async Task<IReadOnlyList<string>> LoadContactFactsAsync(Guid contactId, CancellationToken ct = default)
    {
        return await _context.ContactMemories
            .Where(m => m.ContactId == contactId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(5)
            .Select(m => m.Content)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Persists a compliance event (block/escalate/disclaimer) for audit trail.
    /// Called after every agent reply that triggered a compliance action.
    /// </summary>
    public async Task LogComplianceAsync(
        Guid tenantId,
        Guid conversationId,
        string ruleCode,
        string action,
        Guid? messageId = null)
    {
        var log = ComplianceLog.Create(tenantId, conversationId, ruleCode, action, messageId);
        _context.ComplianceLogs.Add(log);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (Exception)
        {
            // Compliance log write failure must not block the reply flow.
            // Reply already sent — error is observable via DB retry/failure metrics.
            // SPEC-05 §8: "Reply still sent | Retry async".
        }
    }

    private async Task<Dictionary<Guid, MessageResponse>> ProjectMessagesAsync(IReadOnlyList<Message> messages)
    {
        var ids = messages.Select(m => m.Id).ToArray();
        var orderIds = await _context.Orders.AsNoTracking().Where(o => ids.Contains(o.InstructionMessageId))
            .Select(o => new { o.InstructionMessageId, o.ConversationId, o.Id }).ToDictionaryAsync(o => o.InstructionMessageId);
        var imageIds = messages.Where(m => m.PaymentImageId.HasValue).Select(m => m.PaymentImageId!.Value).ToList();
        var assets = await _context.PaymentImageAssets.AsNoTracking().Where(a => imageIds.Contains(a.Id))
            .Select(a => new { a.Id, a.TenantId, a.ConversationId, Image = new PaymentImageResponse(a.Id, "image/png", a.Sha256, a.Width, a.Height) })
            .ToDictionaryAsync(a => a.Id);
        var messageIds = messages.Where(m => m.ContentType == "image").Select(m => m.Id).ToList();
        var dependencies = messageIds.Count == 0 ? [] : await (from job in _context.BackgroundJobs.AsNoTracking()
            join parent in _context.BackgroundJobs.AsNoTracking() on job.DependsOnJobId equals parent.Id
            where job.Kind == "meta_send" && messageIds.Contains(job.MessageId!.Value) && job.Status == "pending" &&
                parent.TenantId == job.TenantId && parent.ConversationId == job.ConversationId && parent.Status != "succeeded"
            select new { job.MessageId, ParentMessageId = parent.MessageId, parent.Status }).ToListAsync();
        return messages.ToDictionary(m => m.Id, m =>
        {
            var dependency = dependencies.FirstOrDefault(d => d.MessageId == m.Id);
            var prerequisite = dependency?.ParentMessageId is Guid parentId ? new PaymentPrerequisiteResponse(parentId,
                dependency.Status == "delivery_unknown" ? "text_unknown" : dependency.Status is "failed" or "suppressed" ? "text_failed" : "awaiting_text") : null;
            var asset = m.PaymentImageId is Guid id ? assets.GetValueOrDefault(id) : null;
            var order = orderIds.GetValueOrDefault(m.Id);
            return ToMessageResponse(m, asset?.TenantId == m.TenantId && asset.ConversationId == m.ConversationId ? asset.Image : null, prerequisite)
                with { OrderId = order?.ConversationId == m.ConversationId ? order.Id : null };
        });
    }

    public static MessageResponse ToMessageResponse(Message msg) => ToMessageResponse(msg, null, null);

    private static MessageResponse ToMessageResponse(Message msg, PaymentImageResponse? image, PaymentPrerequisiteResponse? prerequisite)
    {
        string? senderName = null;
        PaymentInstructionSnapshot? payment = null;
        try
        {
            using var metadata = JsonDocument.Parse(msg.MetadataJson);
            if (metadata.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (metadata.RootElement.TryGetProperty("senderDisplayName", out var sender) && sender.ValueKind == JsonValueKind.String)
                    senderName = sender.GetString();
                if (metadata.RootElement.TryGetProperty("payment", out var snapshot))
                {
                    payment = snapshot.Deserialize<PaymentInstructionSnapshot>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    if (payment?.IsValid() != true) payment = null;
                }
            }
        }
        catch (JsonException) { /* Legacy or malformed metadata must not hide the thread. */ }
        return new MessageResponse(msg.Id, msg.Direction, msg.SenderType, msg.ContentType == "image" ? "Ảnh thanh toán" : msg.Content, msg.ContentType, msg.SentAt,
            msg.ConversationId, msg.Sequence, msg.Revision, msg.DeliveryStatus, msg.ProviderMessageId, msg.ClientRequestId,
            senderName, image, payment, prerequisite);
    }
}
