using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Orders;
using PharmaChat.Domain.Orders;

namespace PharmaChat.Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders").RequireAuthorization("staff").WithTags("Orders");
        group.MapGet("", async (HttpRequest request, AppDbContext db, ITenantAccessor tenant, HttpResponse response, CancellationToken ct) => {
            response.Headers.CacheControl = "no-store";
            if (tenant.TenantId == Guid.Empty) return Results.Forbid();
            var service = new OrderQueryService(db);
            return service.Parse(request.Query) is { } query
                ? Results.Ok(await service.GetAsync(query, ct))
                : Results.BadRequest(new { code = "invalid_orders_query" });
        });
        group.MapGet("/{id:guid}", async (Guid id, AppDbContext db, ITenantAccessor tenant, HttpResponse response, CancellationToken ct) => {
            response.Headers.CacheControl = "no-store";
            if (tenant.TenantId == Guid.Empty) return Results.Forbid();
            return await DetailAsync(db, id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound();
        });
        group.MapGet("/{id:guid}/payment-evidence", async (Guid id, long? beforeSequence, int? pageSize, AppDbContext db, ITenantAccessor tenant, HttpResponse response, CancellationToken ct) => {
            response.Headers.CacheControl = "no-store";
            if (tenant.TenantId == Guid.Empty) return Results.Forbid();
            var size = pageSize ?? 25;
            if (size is < 1 or > 100 || beforeSequence is <= 0) return Results.BadRequest(new { code = "invalid_pagination" });
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct);
            if (order is null) return Results.NotFound();
            var rows = await db.Messages.AsNoTracking().Where(m => m.ConversationId == order.ConversationId && m.Direction == "in" && m.SenderType == "contact" &&
                m.ContentType == "text" && m.Sequence > order.CreatedSequence && (beforeSequence == null || m.Sequence < beforeSequence))
                .OrderByDescending(m => m.Sequence).Take(size + 1).ToListAsync(ct);
            return Results.Ok(new { items = rows.Take(size).Select(ChatService.ToMessageResponse), nextBeforeSequence = rows.Count > size ? rows[size - 1].Sequence : (long?)null });
        });
        group.MapPost("/{id:guid}/report-payment", ReportAsync);
        return app;
    }

    private static async Task<IResult> ReportAsync(Guid id, ReportPaymentRequest input, ClaimsPrincipal user, ITenantAccessor tenant,
        AppDbContext db, DurableMessageService durable, NotificationService notifications, HttpResponse response, CancellationToken ct)
    {
        response.Headers.CacheControl = "no-store";
        if (tenant.TenantId == Guid.Empty || !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Results.Forbid();
        if (input.SourceMessageId == Guid.Empty || input.ExpectedModeRevision < 0) return Results.BadRequest(new { code = "payment_evidence_required" });
        var conversationId = await db.Orders.Where(o => o.Id == id).Select(o => (Guid?)o.ConversationId).SingleOrDefaultAsync(ct);
        if (conversationId is null) return Results.NotFound();
        try {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await durable.LockConversationAsync(conversationId.Value, ct);
                var conv = await db.Conversations.SingleAsync(c => c.Id == conversationId, ct);
                if (conv.ReplyMode != "human" || conv.ModeRevision != input.ExpectedModeRevision) throw new OrderValidationException("mode_changed");
                await new OrderService(db).ReportPaymentAsync(id, input.SourceMessageId, actor, ct);
                conv.AdvanceRevision(); durable.AddEvent(conv);
                await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            });
            durable.Wake(); await notifications.PublishAsync(tenant.TenantId, ct);
            return Results.Ok(await DetailAsync(db, id, ct));
        } catch (OrderValidationException ex) {
            return Results.Json(new { error = ex.Message == "mode_changed" ? "Hội thoại đã đổi chế độ. Hãy tiếp quản và tải lại trước khi ghi nhận." : "Tin khách chưa xác nhận rõ thanh toán cho đúng đơn. Hãy kiểm tra mã đơn và nội dung nguồn.", code = ex.Message }, statusCode: ex.Message == "mode_changed" ? 409 : 400);
        }
    }

    public static async Task<OrderDetailResponse?> DetailAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return null;
        var conv = await db.Conversations.AsNoTracking().SingleAsync(c => c.Id == order.ConversationId, ct);
        var snapshot = JsonSerializer.Deserialize<OrderSnapshot>(order.SnapshotJson)!;
        var rows = await db.OrderItems.AsNoTracking().Where(i => i.OrderId == id).ToListAsync(ct);
        var items = rows.Select(i => JsonSerializer.Deserialize<ConversationCartItem>(i.SnapshotJson)!).OrderBy(i => i.NormalizedCode)
            .Select(i => new OrderItemResponse(i.ProductCode, i.Name, i.Unit, i.Quantity, OrderService.Amount(i.PriceVnd), OrderService.Amount(checked(i.PriceVnd * i.Quantity)), i.StockQuantity,
                new CartSourceResponse(i.ModuleId, i.ModuleCode, i.VersionId, i.GenerationId, i.ChunkIndex, i.ContentHash, i.ChunkHash, i.RowHash))).ToArray();
        var instruction = await db.Messages.AsNoTracking().SingleAsync(m => m.Id == order.InstructionMessageId, ct);
        var source = order.ReportSourceMessageId.HasValue ? await db.Messages.AsNoTracking().SingleAsync(m => m.Id == order.ReportSourceMessageId, ct) : null;
        return new(order.Id, order.ConversationId, order.Code, OrderService.Amount(order.TotalVnd), order.PaymentStatus,
            order.CreatedAt, snapshot, items, OrderService.Amount(order.SubtotalVnd), OrderService.Amount(order.FeeVnd), OrderService.Amount(order.DiscountVnd),
            "not_integrated", ChatService.ToMessageResponse(instruction) with { OrderId = order.Id }, order.ReportedAt, order.ReportActorId,
            await db.Users.Where(u => u.Id == order.ReportActorId).Select(u => u.DisplayName).SingleOrDefaultAsync(ct),
            source is null ? null : ChatService.ToMessageResponse(source), conv.ReplyMode, conv.ModeRevision, OrderService.Disclaimer);
    }
}
