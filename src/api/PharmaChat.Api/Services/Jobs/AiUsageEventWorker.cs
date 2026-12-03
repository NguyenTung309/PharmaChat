using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Services.Jobs;

// One API publisher in the pilot. Send before marking so a crash can replay the invalidation.
public sealed class AiUsageEventWorker(IServiceScopeFactory scopes, IHubContext<ChatHub> hub, JobWakeSignal wake,
    TimeProvider clock, ILogger<AiUsageEventWorker> logger) : BackgroundService
{
    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        var events = new List<UsageEvent>();
        await using (var pending = new SqlCommand("""
            SELECT TOP (100) event_id,tenant_id,attempt_id,created_at
            FROM ai_usage_events WHERE published_at IS NULL ORDER BY created_at,event_id
            """, connection))
        await using (var reader = await pending.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                events.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetDateTimeOffset(3)));

        foreach (var evt in events)
        {
            await hub.Clients.Group($"tenant:{evt.TenantId}").SendAsync("AiUsageChanged",
                new { eventId = evt.Id, attemptId = evt.AttemptId, committedAt = evt.CreatedAt }, ct);
            await using var mark = new SqlCommand("UPDATE ai_usage_events SET published_at=@at WHERE event_id=@id AND published_at IS NULL", connection);
            mark.Parameters.AddWithValue("@at", clock.GetUtcNow());
            mark.Parameters.AddWithValue("@id", evt.Id);
            await mark.ExecuteNonQueryAsync(ct);
        }
        return events.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { if (await RunOnceAsync(stoppingToken) > 0) continue; }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("AI usage events unavailable; persisted events will be retried"); }
            try { await wake.WaitAsync("ai_usage", stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private sealed record UsageEvent(Guid Id, Guid TenantId, Guid AttemptId, DateTimeOffset CreatedAt);
}
