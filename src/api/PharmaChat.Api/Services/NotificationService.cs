using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Audit;
using PharmaChat.Domain.Notifications;

namespace PharmaChat.Api.Services;

public sealed class NotificationService(AppDbContext db, TimeProvider clock, IHubContext<ChatHub> hub,
    ILogger<NotificationService> logger)
{
    // Callers commit this context together with the business mutation, then publish an invalidation.
    public Notification Add(Guid tenant, string eventKey, string title, string body, Guid? jobId = null)
    {
        if (tenant == Guid.Empty || string.IsNullOrWhiteSpace(eventKey) || eventKey.Length > 160 ||
            string.IsNullOrWhiteSpace(title) || title.Length > 256 || body.Length > 1024)
            throw new ArgumentException("Invalid notification.");
        var existing = db.Notifications.Local.FirstOrDefault(n => n.TenantId == tenant && n.EventKey == eventKey)
            ?? db.Notifications.IgnoreQueryFilters().SingleOrDefault(n => n.TenantId == tenant && n.EventKey == eventKey);
        if (existing is not null) return existing;
        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            TenantId = tenant,
            EventKey = eventKey,
            Title = title,
            Body = body,
            JobId = jobId,
            CreatedAt = clock.GetUtcNow()
        };
        db.Notifications.Add(notification);
        return notification;
    }

    public void Audit(Guid tenant, Guid? actor, string action, Guid target, Guid correlation)
    {
        if (tenant == Guid.Empty || target == Guid.Empty || string.IsNullOrWhiteSpace(action) || action.Length > 64)
            throw new ArgumentException("Invalid audit event.");
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenant,
            ActorId = actor,
            ActorType = actor.HasValue ? "staff" : "system",
            Action = action,
            TargetId = target,
            CorrelationId = correlation,
            CreatedAt = clock.GetUtcNow()
        });
    }

    public async Task<bool> MarkReadAsync(Guid tenant, Guid user, Guid id, CancellationToken ct)
    {
        if (!await db.Notifications.AnyAsync(n => n.Id == id && n.TenantId == tenant, ct)) return false;
        if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                INSERT INTO notification_reads(tenant_id,notification_id,user_id,read_at)
                SELECT {tenant},{id},{user},{clock.GetUtcNow()}
                WHERE NOT EXISTS (SELECT 1 FROM notification_reads WITH (UPDLOCK,HOLDLOCK)
                    WHERE tenant_id={tenant} AND notification_id={id} AND user_id={user});
                IF @@ROWCOUNT=1
                    INSERT INTO audit_logs(id,tenant_id,actor_id,actor_type,action,target_id,correlation_id,created_at)
                    VALUES(NEWID(),{tenant},{user},'staff','notification.read',{id},{id},{clock.GetUtcNow()});
                COMMIT TRANSACTION;
                """, ct);
        }
        else if (!await db.NotificationReads.AnyAsync(r => r.TenantId == tenant && r.NotificationId == id && r.UserId == user, ct))
        {
            db.NotificationReads.Add(new NotificationRead { TenantId = tenant, NotificationId = id, UserId = user, ReadAt = clock.GetUtcNow() });
            Audit(tenant, user, "notification.read", id, id);
            await db.SaveChangesAsync(ct);
        }
        await PublishAsync(tenant, ct);
        return true;
    }

    public async Task PublishAsync(Guid tenant, CancellationToken ct = default)
    {
        try { await hub.Clients.Group($"tenant:{tenant}").SendAsync("NotificationsChanged", new { }, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        { logger.LogWarning("Notification broadcast unavailable; clients will refetch persisted state"); }
    }

    public async Task PublishJobAsync(Guid tenant, Guid jobId, CancellationToken ct = default)
    {
        try { await hub.Clients.Group($"tenant:{tenant}").SendAsync("JobChanged", new { jobId }, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        { logger.LogWarning("Job broadcast unavailable; reconnect or refresh reads persisted state"); }
    }
}
