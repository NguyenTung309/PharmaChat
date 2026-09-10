using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;

namespace PharmaChat.Api.Services;

public sealed class ChatService
{
    private readonly AppDbContext _context;

    public ChatService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ConversationResponse>> GetConversationsAsync()
    {
        var conversations = await _context.Conversations
            .OrderByDescending(c => c.LastMessageAt)
            .ToListAsync();

        var result = new List<ConversationResponse>();
        foreach (var conv in conversations)
        {
            Contact? contact = null;
            if (conv.ContactId.HasValue)
            {
                contact = await _context.Contacts.FindAsync(conv.ContactId.Value);
            }

            var lastMessage = await _context.Messages
                .Where(m => m.ConversationId == conv.Id)
                .OrderByDescending(m => m.SentAt)
                .FirstOrDefaultAsync();

            result.Add(new ConversationResponse(
                conv.Id,
                conv.Platform,
                new ContactInfo(contact?.Id ?? Guid.Empty, contact?.DisplayName ?? "Unknown", contact?.Phone),
                lastMessage is not null ? ToMessageResponse(lastMessage) : null,
                conv.Status,
                null,
                conv.LastMessageAt ?? conv.CreatedAt));
        }

        return result;
    }

    public async Task<ConversationDetailResponse?> GetConversationDetailAsync(Guid conversationId)
    {
        var conv = await _context.Conversations.FindAsync(conversationId);
        if (conv is null)
            return null;

        Contact? contact = null;
        if (conv.ContactId.HasValue)
        {
            contact = await _context.Contacts.FindAsync(conv.ContactId.Value);
        }

        var messages = await _context.Messages
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.SentAt)
            .Take(50)
            .ToListAsync();

        List<ContactMemory> memories;
        if (conv.ContactId.HasValue)
        {
            memories = await _context.ContactMemories
                .Where(m => m.ContactId == conv.ContactId.Value)
                .ToListAsync();
        }
        else
        {
            memories = new List<ContactMemory>();
        }

        return new ConversationDetailResponse(
            conv.Id,
            conv.Platform,
            new ContactInfo(contact?.Id ?? Guid.Empty, contact?.DisplayName ?? "Unknown", contact?.Phone),
            messages.Select(ToMessageResponse).ToList(),
            new CustomerMemoryResponse(memories.Select(m => new MemoryItem(m.MemoryType, m.Content, m.Confidence)).ToList()));
    }

    public async Task<Result<MessageResponse>> SendHumanReplyAsync(Guid conversationId, string content, Guid userId)
    {
        var conv = await _context.Conversations.FindAsync(conversationId);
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

    public async Task<Result<MessageResponse>> ReceiveInboundMessageAsync(
        Guid tenantId, string platform, string externalThreadId, string senderId, string content)
    {
        Conversation? conv = null;
        
        // Try to find existing conversation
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
            // Create new conversation
            conv = Conversation.Create(tenantId, platform, externalThreadId);
            _context.Conversations.Add(conv);
        }

        var message = Message.Create(
            conv.Id,
            tenantId,
            "in",
            "contact",
            content);

        _context.Messages.Add(message);
        conv.SetLastMessage(message.SentAt);
        await _context.SaveChangesAsync();

        return Result<MessageResponse>.Ok(ToMessageResponse(message));
    }

    public async Task<Result<MessageResponse>> SendAiReplyAsync(Guid conversationId, string content)
    {
        var conv = await _context.Conversations.FindAsync(conversationId);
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

    private static MessageResponse ToMessageResponse(Message msg)
    {
        return new MessageResponse(msg.Id, msg.Direction, msg.SenderType, msg.Content, msg.ContentType, msg.SentAt);
    }
}
