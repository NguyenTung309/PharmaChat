using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Domain.Jobs;

namespace PharmaChat.Api.Services.Jobs;

public sealed class AgentTurnJobHandler(AppDbContext db, IChatAgent agent, ConversationHistoryReader history,
    ChatService chat, DurableMessageService messages, ILogger<AgentTurnJobHandler> logger) : IJobHandler
{
    public string Kind => "agent_turn";
    public async Task HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct)
    {
        var inbound = await db.Messages.SingleAsync(m => m.Id == job.MessageId && m.ConversationId == job.ConversationId, ct);
        var conv = await db.Conversations.SingleAsync(c => c.Id == job.ConversationId, ct);
        if (!DurableMessageService.IsCurrentAiTurn(conv, job)) throw new JobLeaseLostException();
        await context.ReportProgressAsync("generating", 0, 1, ct);
        var turns = await history.ReadAsync(conv.Id, inbound.Id, ct);
        var facts = conv.ContactId.HasValue ? await chat.LoadContactFactsAsync(conv.ContactId.Value, ct) : [];
        var cart = await db.ConversationCarts.AsNoTracking().Include(c => c.Items).SingleOrDefaultAsync(c => c.ConversationId == conv.Id && c.TenantId == job.TenantId, ct);
        var cartContext = new SalesCartContext(cart?.Revision ?? 0, new(cart?.RecipientName, cart?.Phone, cart?.Address),
            cart?.Items.Select(i => new SalesCartItem(i.ProductCode, i.Name, i.Unit, i.Quantity, i.PriceVnd)).ToArray() ?? [],
            cart?.QuoteFingerprint is null ? null : cart.QuoteRevision, cart?.QuoteFingerprint);
        var timer = Stopwatch.StartNew();
        var reply = await agent.ReplyAsync(new ChatAgentRequest(job.TenantId, conv.Id, null, inbound.Content, turns,
            conv.RecipientPsid, "messenger", ContactFacts: facts, ContactId: conv.ContactId,
            MessageId: inbound.Id, JobId: job.Id, AttemptNumber: job.Attempts, Cart: cartContext), ct);
        MessageMetrics.Duration.Record(timer.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("stage", "agent"));
        logger.LogInformation("Agent turn {JobId} took {ElapsedMs}ms", job.Id, timer.ElapsedMilliseconds);
        if (string.IsNullOrWhiteSpace(reply.Text) || reply.Text.Length > 20000) throw new JobFailureException("job_processing_failed", false);
        await messages.CommitAgentAsync(job, reply, ct);
    }
}
