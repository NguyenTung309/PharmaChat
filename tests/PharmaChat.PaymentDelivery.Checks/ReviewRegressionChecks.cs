using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Text.Json;
using PharmaChat.Api.Services;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static async Task ReviewRegressionChecks(RagChunk evidence)
    {
        await using var db = Db();
        var conv = Conversation.Create(Tenant, "messenger", "retry-cd-" + Guid.NewGuid()); db.Conversations.Add(conv); await db.SaveChangesAsync();
        var id = await NewCheckout(conv.Id, 2, evidence);
        var order = await db.Orders.SingleAsync(o => o.Id == id);
        var rollbackSource = await Evidence(conv.Id, "tôi đã thanh toán đơn " + order.Code);
        try { await ApplyReport(id, rollbackSource.Id, interceptor: new RollbackReport()); throw new Exception("FAIL report rollback fault"); }
        catch (InjectedCheckoutFault) { passed++; }
        db.ChangeTracker.Clear();
        Check((await db.Orders.SingleAsync(o => o.Id == id)).PaymentStatus == "awaiting_payment" && !await db.OrderEvents.AnyAsync(e => e.OrderId == id && e.Kind == "customer_reported_paid") && !await db.Notifications.AnyAsync(n => n.OrderId == id), "Report fault rolls back event/state/notification together");
        var fault = new RetryReport();
        await Turn(conv.Id, "tôi đã thanh toán đơn " + order.Code, new(SalesActionKind.ReportPayment, Guid.Empty, 0, new(), [], OrderCode: order.Code), [], fault);
        db.ChangeTracker.Clear();
        Check(fault.Triggered && (await db.Orders.SingleAsync(o => o.Id == id)).PaymentStatus == "customer_reported_paid", "Execution-strategy retry reapplies original ReportPayment action");
        Check(await db.OrderEvents.CountAsync(e => e.OrderId == id && e.Kind == "customer_reported_paid") == 1 && await db.Notifications.CountAsync(n => n.OrderId == id) == 1, "Retry commits exactly one report event/notification");
        var detail = (await new ChatService(db).GetConversationDetailAsync(conv.Id))!;
        var message = detail.Messages.Single(m => m.Id == order.InstructionMessageId);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(message, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Check(json.RootElement.TryGetProperty("orderId", out var reference) && reference.GetGuid() == id, "Instruction has direct authorized order ID independent of bounded profile");
    }
    private sealed class RollbackReport : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<PharmaChat.Domain.Notifications.Notification>().Any(e => e.State == EntityState.Added)) throw new InjectedCheckoutFault();
            return ValueTask.FromResult(result);
        }
    }
    private sealed class RetryReport : SaveChangesInterceptor
    {
        public bool Triggered { get; private set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!Triggered && eventData.Context!.ChangeTracker.Entries<Message>().Any(e => e.State == EntityState.Added && e.Entity.Content.StartsWith("Huyền đã ghi nhận lời"))) {
                Triggered = true; throw new TimeoutException("Fixture transient error after report staging, before Agent message save.");
            }
            return ValueTask.FromResult(result);
        }
    }
}
