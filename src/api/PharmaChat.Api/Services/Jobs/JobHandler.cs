using PharmaChat.Domain.Jobs;

namespace PharmaChat.Api.Services.Jobs;

public interface IJobHandler
{
    string Kind { get; }
    Task HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct);
}

public sealed class JobExecutionContext(SqlJobStore store, BackgroundJob job)
{
    public async Task ReportProgressAsync(string phase, int completed, int? total, CancellationToken ct = default)
    {
        if (!await store.ReportProgressAsync(job.Id, job.Fence, phase, completed, total, ct)) throw new JobLeaseLostException();
    }

    public async Task MarkDispatchStartedAsync(CancellationToken ct = default)
    {
        if (!await store.MarkDispatchStartedAsync(job.Id, job.Fence, ct)) throw new JobLeaseLostException();
    }
}

public sealed class JobLeaseLostException : Exception;

public sealed class JobFailureException(string code, bool retryable, bool outcomeKnown = false, TimeSpan? retryAfter = null) : Exception("Job processing failed")
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;
    public bool OutcomeKnown { get; } = outcomeKnown;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
