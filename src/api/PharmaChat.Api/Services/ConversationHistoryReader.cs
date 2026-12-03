using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.Api.Services;

public sealed class ConversationHistoryReader(AppDbContext db)
{
    public async Task<IReadOnlyList<ChatTurn>> ReadAsync(Guid conversationId, Guid currentMessageId, CancellationToken ct = default)
    {
        var current = await db.Messages.SingleAsync(m => m.Id == currentMessageId && m.ConversationId == conversationId, ct);
        var messages = await db.Messages.Where(m => m.ConversationId == conversationId && m.Id != currentMessageId &&
                (m.Sequence < current.Sequence || m.ReplyToSequence < current.Sequence) &&
                m.DeliveryStatus != "suppressed" && (m.Direction == "in" || m.SenderType == "agent" || m.DeliveryStatus == "sent" || m.DeliveryStatus == "legacy"))
            .OrderByDescending(m => m.Sequence).Take(40).ToListAsync(ct);
        return messages.AsEnumerable().Reverse().Select(m => new ChatTurn(m.Direction == "in" ? "user" : "assistant",
            m.ContentType == "image" ? "[Ảnh thanh toán]" : m.Content)).ToList();
    }
}
