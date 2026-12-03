using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;

namespace PharmaChat.Api.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization("staff");
        group.MapGet("", ListAsync);
        group.MapPost("/{id:guid}/read", async (Guid id, ClaimsPrincipal user, NotificationService notifications, CancellationToken ct) =>
            await notifications.MarkReadAsync(Guid.Parse(user.FindFirst("tenant_id")!.Value),
                Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), id, ct)
                ? Results.Ok(new { isRead = true }) : Results.NotFound());
        return app;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, AppDbContext db, int? page, int? pageSize, CancellationToken ct)
    {
        var p = page ?? 1; var size = pageSize ?? 20;
        if (p < 1 || p > 100000 || size < 1 || size > 100) return Results.BadRequest(new { error = "Invalid pagination" });
        var tenant = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        var actor = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var query = db.Notifications.AsNoTracking().Where(n => n.TenantId == tenant);
        var reads = db.NotificationReads.Where(r => r.TenantId == tenant && r.UserId == actor);
        var total = await query.CountAsync(ct);
        var unreadCount = await query.CountAsync(n => !reads.Any(r => r.NotificationId == n.Id), ct);
        var items = await query.OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Skip((p - 1) * size).Take(size)
            .Select(n => new { n.Id, n.Title, n.Body, n.JobId, n.OrderId, n.CreatedAt,
                ConversationId = n.ConversationId ?? db.BackgroundJobs.Where(j => j.Id == n.JobId).Select(j => j.ConversationId).FirstOrDefault(),
                IsRead = reads.Any(r => r.NotificationId == n.Id) }).ToListAsync(ct);
        return Results.Ok(new { items, total, unreadCount, page = p, pageSize = size });
    }
}
