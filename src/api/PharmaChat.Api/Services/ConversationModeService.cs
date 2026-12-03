using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Audit;

namespace PharmaChat.Api.Services;

public sealed class ConversationModeService(AppDbContext db, DurableMessageService messages, TimeProvider clock)
{
    public async Task<Conversation?> ChangeModeAsync(Guid conversationId, string targetMode, long expectedRevision, Guid actorId, CancellationToken ct = default)
    {
        if (targetMode is not ("ai" or "human") || expectedRevision < 0) throw new ArgumentException("Invalid mode.");
        var result = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
            if (db.Database.IsRelational()) await messages.LockConversationAsync(conversationId, ct);
            var conv = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId, ct);
            if (conv is null) return null;
            if (conv.ModeRevision != expectedRevision) throw new ConversationModeConflictException("mode_changed");
            if (conv.ReplyMode == targetMode) return conv;
            conv.ChangeMode(targetMode, actorId, clock.GetUtcNow());
            if (targetMode == "human" && db.Database.IsRelational())
            {
                // Dispatch decisions already committed may be in flight at Meta; keep their real outcome.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE m SET delivery_status='suppressed',revision=m.revision+1
                    FROM messages m JOIN background_jobs j ON j.message_id=m.id AND j.tenant_id=m.tenant_id
                    WHERE j.tenant_id={conv.TenantId} AND j.conversation_id={conv.Id} AND j.kind='meta_send'
                        AND m.sender_type='agent' AND j.dispatch_started=0 AND j.status IN ('pending','retry_wait','running');
                    UPDATE j SET status='suppressed',fence=fence+1,lease_owner=NULL,lease_until=NULL,updated_at={clock.GetUtcNow()}
                    FROM background_jobs j WHERE j.tenant_id={conv.TenantId} AND j.conversation_id={conv.Id}
                        AND j.status IN ('pending','retry_wait','running') AND (j.kind='agent_turn' OR
                        (j.kind='meta_send' AND j.dispatch_started=0 AND EXISTS(SELECT 1 FROM messages m WHERE m.id=j.message_id AND m.tenant_id=j.tenant_id AND m.sender_type='agent')));
                    """, ct);
            }
            messages.AddEvent(conv);
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), TenantId = conv.TenantId, ActorId = actorId, ActorType = "staff",
                Action = "conversation.mode." + targetMode, TargetId = conv.Id, CorrelationId = Guid.NewGuid(), CreatedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return conv;
        });
        messages.Wake();
        return result;
    }
}
