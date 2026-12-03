using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Api.Services.Orders;
using PharmaChat.Agents.Core.Chat;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static Guid browserOrderId, browserReportSourceId;
    private static async Task<Message> Evidence(Guid conversation, string text, string direction = "in")
    {
        await using var db = Db(); var message = Message.Create(conversation, Tenant, direction, direction == "in" ? "contact" : "agent", text);
        db.Messages.Add(message); await db.SaveChangesAsync(); return message;
    }
    private static async Task ApplyReport(Guid orderId, Guid source, Guid? actor = null, Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor? interceptor = null)
    {
        await using var db = Db(interceptor: interceptor);
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
            db.ChangeTracker.Clear(); await using var tx = await db.Database.BeginTransactionAsync();
            var conversation = await db.Orders.Where(o => o.Id == orderId).Select(o => o.ConversationId).SingleAsync();
            await new DurableMessageService(db, new SqlJobStore(db, TimeProvider.System), new JobWakeSignal(), TimeProvider.System).LockConversationAsync(conversation, default);
            await new OrderService(db).ReportPaymentAsync(orderId, source, actor, default); await db.SaveChangesAsync(); await tx.CommitAsync();
        });
    }
    private static async Task ExpectReportRejected(Guid order, Guid source, string name)
    {
        try { await ApplyReport(order, source); throw new Exception("FAIL " + name); }
        catch (OrderValidationException) { passed++; }
    }
    private static async Task PaymentReportSqlChecks(Order first, RagChunk evidence)
    {
        await using var db = Db();
        foreach (var text in new[] { "chưa chuyển khoản", "sẽ thanh toán", "đã chuyển khoản chưa?", "tôi đã chuyển khoản cho đơn " + Snapshot.OrderCode })
            await ExpectReportRejected(first.Id, (await Evidence(first.ConversationId, text)).Id, "Reject actual SQL source " + text);
        await ExpectReportRejected(first.Id, (await Evidence(first.ConversationId, "tôi đã chuyển khoản", "out")).Id, "Reject outbound evidence");
        var foreign = Conversation.Create(Tenant, "messenger", "foreign-cd-" + Guid.NewGuid()); db.Conversations.Add(foreign); await db.SaveChangesAsync();
        await ExpectReportRejected(first.Id, (await Evidence(foreign.Id, "tôi đã chuyển khoản")).Id, "Reject other conversation evidence");
        await ExpectReportRejected(first.Id, first.SourceMessageId, "Reject pre-order consent source");
        var secondId = await NewCheckout(first.ConversationId, 3, evidence);
        var second = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == secondId);
        var ambiguous = await Evidence(first.ConversationId, "tôi đã chuyển khoản");
        await ExpectReportRejected(first.Id, ambiguous.Id, "Two eligible orders require explicit customer code");
        var paidSecond = await Evidence(first.ConversationId, "tôi đã thanh toán đơn " + second.Code);
        await Task.WhenAll(ApplyReport(secondId, paidSecond.Id), ApplyReport(secondId, paidSecond.Id, Guid.NewGuid()));
        db.ChangeTracker.Clear(); second = await db.Orders.SingleAsync(o => o.Id == secondId);
        Check(second.PaymentStatus == "customer_reported_paid" && second.ReportSourceMessageId == paidSecond.Id, "Concurrent reports accept customer's source once");
        Check(await db.OrderEvents.CountAsync(e => e.OrderId == secondId && e.Kind == "customer_reported_paid") == 1 && await db.Notifications.CountAsync(n => n.OrderId == secondId) == 1, "SQL one transition/event/notification under race");
        var originalTime = second.ReportedAt; var originalActor = second.ReportActorId;
        await ApplyReport(secondId, paidSecond.Id, Guid.NewGuid()); db.ChangeTracker.Clear(); second = await db.Orders.SingleAsync(o => o.Id == secondId);
        Check(second.ReportedAt == originalTime && second.ReportActorId == originalActor, "Duplicate preserves first actor/time/source");
        await ExpectReportRejected(first.Id, ambiguous.Id, "Historical ambiguity stays rejected after second order is paid");
        await Turn(first.ConversationId, "tôi đã thanh toán đơn " + first.Code, new(SalesActionKind.ReportPayment, Guid.Empty, 0, new(), [], OrderCode: first.Code), []);
        db.ChangeTracker.Clear();
        Check((await db.Orders.SingleAsync(o => o.Id == first.Id)).PaymentStatus == "customer_reported_paid", "Agent reports against order without cart revision authority");
        try { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE orders SET snapshot_json=N'{{}}' WHERE id={first.Id}"); throw new Exception("FAIL mutable order snapshot"); }
        catch (SqlException ex) when (ex.Number == 51000) { passed++; }
        var uiConv = Conversation.Create(Tenant, "messenger", "cd-browser-" + Guid.NewGuid()); uiConv.SetMessengerIdentity("fixture-page", "fixture-browser"); db.Conversations.Add(uiConv); await db.SaveChangesAsync();
        browserOrderId = await NewCheckout(uiConv.Id, 2, evidence);
        browserReportSourceId = (await Evidence(uiConv.Id, "Tôi đã chuyển khoản")).Id;
        for (var i = 0; i < 60; i++) await Evidence(uiConv.Id, "Tin tiếp theo " + i);
        db.ChangeTracker.Clear(); var current = await db.Conversations.SingleAsync(c => c.Id == uiConv.Id); current.ChangeMode("human", Guid.Parse("20000000-0000-0000-0000-000000000001"), DateTimeOffset.UtcNow); await db.SaveChangesAsync();
    }
}
