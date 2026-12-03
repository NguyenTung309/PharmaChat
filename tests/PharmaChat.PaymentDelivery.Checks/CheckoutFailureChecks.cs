using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PharmaChat.Api.Services;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static async Task<(Guid Conversation, ConversationCart Cart)> PreparedQuote(RagChunk evidence)
    {
        await using var db = Db(); var conv = Conversation.Create(Tenant, "messenger", "cd-failure-" + Guid.NewGuid()); db.Conversations.Add(conv); await db.SaveChangesAsync();
        var inbound = await Turn(conv.Id, "thanh toán", new(SalesActionKind.RequestCheckout, Guid.Empty, 0, new("Khách CD", "0901234567", "Địa chỉ thử nghiệm"), [new("CD01", 2, evidence.EvidenceRef!)]), [evidence]);
        var cart = await db.ConversationCarts.SingleAsync(c => c.ConversationId == conv.Id);
        var quote = await db.Messages.SingleAsync(m => m.Id == cart.QuoteMessageId); quote.SetDelivery("sent"); cart.QuoteSentInboundFloor = inbound.Sequence; await db.SaveChangesAsync();
        return (conv.Id, cart);
    }
    private static SalesAction Confirm(ConversationCart cart) => new(SalesActionKind.RequestCheckout, Guid.Empty, cart.Revision, new(), [], cart.QuoteRevision, cart.QuoteFingerprint);
    private static async Task CheckoutFailureChecks(RagChunk evidence)
    {
        foreach (var phase in new[] { "text", "order" }) {
            var prepared = await PreparedQuote(evidence);
            try { await Turn(prepared.Conversation, "đồng ý", Confirm(prepared.Cart), [evidence], new CheckoutFault(phase)); throw new Exception("FAIL injected rollback " + phase); }
            catch (InjectedCheckoutFault) { passed++; }
            await using var db = Db();
            Check(!await db.Orders.AnyAsync(o => o.ConversationId == prepared.Conversation) && await db.Messages.CountAsync(m => m.ConversationId == prepared.Conversation && m.Direction == "out") == 1 &&
                await db.SalesActionReceipts.CountAsync(r => r.ConversationId == prepared.Conversation) == 1 && await db.BackgroundJobs.CountAsync(j => j.ConversationId == prepared.Conversation && j.Kind == "meta_send") == 1,
                "Injected " + phase + " failure rolls back order/receipt/messages/jobs");
            await Turn(prepared.Conversation, "đồng ý", Confirm(prepared.Cart), [evidence]);
            Check(await db.Orders.CountAsync(o => o.ConversationId == prepared.Conversation) == 1, "Retry after " + phase + " rollback creates one order");
        }
        var missingBank = await PreparedQuote(evidence);
        await using (var db = Db()) {
            var bank = await db.BankSettings.SingleAsync(); db.BankSettings.Remove(bank); await db.SaveChangesAsync();
            await Turn(missingBank.Conversation, "đồng ý", Confirm(missingBank.Cart), [evidence]);
            Check(!await db.Orders.AnyAsync(o => o.ConversationId == missingBank.Conversation) && await db.SalesActionReceipts.CountAsync(r => r.ConversationId == missingBank.Conversation) == 1, "Missing bank creates no order or validated receipt");
            db.BankSettings.Add(bank); await db.SaveChangesAsync();
        }
        var unsent = await PreparedQuote(evidence);
        await using (var db = Db()) { var quote = await db.Messages.SingleAsync(m => m.Id == unsent.Cart.QuoteMessageId); quote.SetDelivery("queued"); await db.SaveChangesAsync(); }
        await Turn(unsent.Conversation, "đồng ý", Confirm(unsent.Cart), [evidence]);
        await using (var db = Db()) Check(!await db.Orders.AnyAsync(o => o.ConversationId == unsent.Conversation), "Unsent quote cannot checkout");
        var stale = await PreparedQuote(evidence);
        await using (var db = Db()) { var conv = await db.Conversations.SingleAsync(c => c.Id == stale.Conversation); conv.ChangeMode("human", Guid.NewGuid(), DateTimeOffset.UtcNow); await db.SaveChangesAsync(); }
        try { await Turn(stale.Conversation, "đồng ý", Confirm(stale.Cart), [evidence]); throw new Exception("FAIL checkout in human mode"); }
        catch (PharmaChat.Api.Services.Jobs.JobLeaseLostException) { passed++; }
        await using (var db = Db()) Check(!await db.Orders.AnyAsync(o => o.ConversationId == stale.Conversation), "Human mode rejects Agent order");
    }
    private sealed class InjectedCheckoutFault : Exception;
    private sealed class CheckoutFault(string phase) : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            if (phase == "text" && db.ChangeTracker.Entries<Message>().Any(e => e.Entity.Direction == "out" && e.Entity.Content.Contains("QR chưa sẵn sàng")) ||
                phase == "order" && db.ChangeTracker.Entries<Order>().Any()) throw new InjectedCheckoutFault();
            return ValueTask.FromResult(result);
        }
    }
}
