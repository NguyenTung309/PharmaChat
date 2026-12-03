using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Services.Jobs;

// Pilot runs one API instance. Publish before marking; a crash replays an invalidation safely.
public sealed class ChatEventWorker(IServiceScopeFactory scopes, IHubContext<ChatHub> hub, JobWakeSignal wake,
    TimeProvider clock, ILogger<ChatEventWorker> logger) : BackgroundService
{
    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var events = await db.ChatEvents.IgnoreQueryFilters().Where(e => e.PublishedAt == null)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).Take(100).ToListAsync(ct);
        foreach (var evt in events)
        {
            await hub.Clients.Group($"tenant:{evt.TenantId}").SendAsync("ChatChanged",
                new { eventId = evt.Id, evt.ConversationId, evt.Revision, committedAt = evt.CreatedAt }, ct);
            await hub.Clients.Group($"tenant:{evt.TenantId}").SendAsync("NotificationsChanged", new { }, ct);
            evt.PublishedAt = clock.GetUtcNow();
            MessageMetrics.Duration.Record((evt.PublishedAt.Value - evt.CreatedAt).TotalMilliseconds,
                new KeyValuePair<string, object?>("stage", "outbox"));
        }
        await db.SaveChangesAsync(ct);
        return events.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { if (await RunOnceAsync(stoppingToken) > 0) continue; }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Realtime outbox unavailable; persisted events will be retried"); }
            try { await wake.WaitAsync("realtime", stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
