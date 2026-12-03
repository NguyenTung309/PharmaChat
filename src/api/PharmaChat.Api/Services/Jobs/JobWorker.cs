using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Services.Jobs;

public sealed class JobWorker(IServiceScopeFactory scopes, ILogger<JobWorker> logger,
    JobWakeSignal? wake = null, IConfiguration? configuration = null) : BackgroundService
{
    private readonly string _workerId = "api-" + Guid.NewGuid().ToString("N");

    public async Task<bool> RunOnceAsync(CancellationToken ct = default, string? lane = null)
    {
        await using var claimScope = scopes.CreateAsyncScope();
        var store = claimScope.ServiceProvider.GetRequiredService<SqlJobStore>();
        var job = await store.ClaimAsync(_workerId, ct, lane);
        if (job is null) return false;
        MessageMetrics.Duration.Record(Math.Max(0, (DateTimeOffset.UtcNow - job.NextRunAt).TotalMilliseconds),
            new KeyValuePair<string, object?>("stage", "queue"), new KeyValuePair<string, object?>("kind", job.Kind));

        await using var executionScope = scopes.CreateAsyncScope();
        executionScope.ServiceProvider.GetRequiredService<TenantAccessor>().Set(job.TenantId);
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = MaintainLeaseAsync(store, job.Id, job.Fence, execution);
        try
        {
            var handlers = executionScope.ServiceProvider.GetServices<IJobHandler>().Where(h => h.Kind == job.Kind).ToArray();
            if (handlers.Length != 1) throw new JobFailureException("handler_not_registered", false);
            await handlers[0].HandleAsync(job, new JobExecutionContext(store, job), execution.Token);
            if (!execution.IsCancellationRequested) await store.CompleteAsync(job.Id, job.Fence, ct);
        }
        catch (OperationCanceledException) when (execution.IsCancellationRequested) { }
        catch (JobLeaseLostException) { }
        catch (Exception ex)
        {
            if (!execution.IsCancellationRequested)
            {
                var failure = ex as JobFailureException;
                await store.FailAsync(job.Id, job.Fence, failure?.Code ?? "job_processing_failed",
                    failure?.Retryable ?? true, failure?.OutcomeKnown ?? false, ct, failure?.RetryAfter);
                wake?.Pulse();
                logger.LogWarning("Job {JobId} did not complete; persisted a sanitized failure code", job.Id);
            }
        }
        finally
        {
            await execution.CancelAsync();
            try { await heartbeat; } catch (OperationCanceledException) { }
        }
        return true;
    }

    private async Task MaintainLeaseAsync(SqlJobStore store, Guid id, long fence, CancellationTokenSource execution)
    {
        try
        {
            while (!execution.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(20), execution.Token);
                if (!await store.HeartbeatAsync(id, fence, execution.Token))
                { await execution.CancelAsync(); return; }
            }
        }
        catch (OperationCanceledException) when (execution.IsCancellationRequested) { }
        catch (Exception)
        {
            logger.LogWarning("Job {JobId} lost its heartbeat; recovery will check the persisted lease", id);
            await execution.CancelAsync();
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var ai = Math.Clamp(configuration?.GetValue<int?>("Jobs:AgentConcurrency") ?? 2, 1, 16);
        var send = Math.Clamp(configuration?.GetValue<int?>("Jobs:SendConcurrency") ?? 2, 1, 16);
        return Task.WhenAll(Enumerable.Range(0, ai).Select(_ => RunLaneAsync("agent_turn", stoppingToken))
            .Concat(Enumerable.Range(0, send).Select(_ => RunLaneAsync("meta_send", stoppingToken)))
            .Append(RunLaneAsync("other", stoppingToken)));
    }

    private async Task RunLaneAsync(string lane, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var handled = await RunOnceAsync(stoppingToken, lane);
                if(lane=="other")
                {
                    await using var cleanupScope=scopes.CreateAsyncScope();
                    var cleanup=cleanupScope.ServiceProvider.GetService<KbArtifactCleanup>();
                    handled |= cleanup is not null && await cleanup.RunOnceAsync(stoppingToken);
                }
                if (handled) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Job store temporarily unavailable; worker will retry"); }
            try
            {
                if (wake is not null) await wake.WaitAsync(lane, stoppingToken);
                else await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
