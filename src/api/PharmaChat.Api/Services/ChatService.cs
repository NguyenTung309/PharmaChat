using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Compliance;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;

namespace PharmaChat.Api.Services;

public sealed class ChatService
{
    private readonly AppDbContext _context;
    private readonly CachedConversationMeta _cache;

    public ChatService(AppDbContext context, CachedConversationMeta cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<IReadOnlyList<ConversationResponse>> GetConversationsAsync()
    {
        var conversations = await _context.Conversations
            .OrderByDescending(c => c.LastMessageAt)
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
            .Select(g => g.OrderByDescending(m => m.SentAt).First())
            .ToListAsync();
        var lastMsgDict = lastMessages.ToDictionary(m => m.ConversationId);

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
                lastMsg is not null ? ToMessageResponse(lastMsg) : null,
                conv.Status,
                null,
                conv.LastMessageAt ?? conv.CreatedAt);
        }).ToList();
    }

    public async Task<ConversationDetailResponse?> GetConversationDetailAsync(Guid conversationId)
    {
        // Fetch the conversation first: the global tenant query filter ensures this
        // only returns conversations belonging to the current tenant.  This also
        // prevents a cross-tenant cache hit — the cache is keyed by conversationId
        // alone, so without this check tenant B could read tenant A's cached data.
        var conv = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv is null)
            return null;

        var cached = await _cache.GetDetailAsync(conversationId).ConfigureAwait(false);
        if (cached is not null)
            return cached;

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
            .OrderByDescending(m => m.SentAt)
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

        var result = new ConversationDetailResponse(
            conv.Id,
            conv.Platform,
            new ContactInfo(contact?.Id ?? Guid.Empty, contact?.DisplayName ?? "Unknown", contact?.Phone),
            messages.Select(ToMessageResponse).ToList(),
            new CustomerMemoryResponse(memories.Select(m => new MemoryItem(m.MemoryType, m.Content, m.Confidence)).ToList()));

        await _cache.SetDetailAsync(result).ConfigureAwait(false);

        return result;
    }

    public async Task<Result<MessageResponse>> SendHumanReplyAsync(Guid conversationId, string content, Guid userId)
    {
        var conv = await _context.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv is null)
            return Result<MessageResponse>.Fail("Khong tim thay cuoc tro chuyen");

        var message = Message.Create(
            conversationId,
            conv.TenantId,
            "out",
            "user",
            content);

        _context.Messages.Add(message);
        conv.SetLastMessage(message.SentAt);
        await _context.SaveChangesAsync();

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
        await _context.SaveChangesAsync();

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

    public async Task InvalidateConversationCacheAsync(Guid conversationId)
    {
        await _cache.InvalidateAsync(conversationId).ConfigureAwait(false);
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

    private static MessageResponse ToMessageResponse(Message msg)
    {
        return new MessageResponse(msg.Id, msg.Direction, msg.SenderType, msg.Content, msg.ContentType, msg.SentAt);
    }
}