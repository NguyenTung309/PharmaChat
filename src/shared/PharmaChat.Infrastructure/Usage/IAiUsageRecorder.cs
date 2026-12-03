namespace PharmaChat.Infrastructure.Usage;

public interface IAiUsageRecorder
{
    Task<bool> TryBeginAsync(AiUsageStart start, CancellationToken ct = default);
    Task MarkDispatchAsync(Guid tenantId, Guid attemptId, CancellationToken ct = default);
    Task CompleteAsync(Guid tenantId, Guid attemptId, AiUsageCompletion completion, CancellationToken ct = default);
}
