using Microsoft.Data.SqlClient;

namespace PharmaChat.Infrastructure.Usage;

// Shared lifecycle for the chat SDK and the self-learning HTTP client.
public static class AiUsageCall
{
    public static async Task<T> RunAsync<T>(IAiUsageRecorder recorder, AiUsageStart start,
        Func<CancellationToken, Task<(T Result, AiUsageCompletion Usage)>> call, CancellationToken ct = default)
    {
        if (!await recorder.TryBeginAsync(start, ct)) throw new AiBudgetExceededException();
        try { await recorder.MarkDispatchAsync(start.Context.TenantId, start.AttemptId, ct); }
        catch
        {
            // The recorder checks the persisted marker before releasing any reservation.
            try { await CompleteAsync(recorder, start, new("failed", "usage_priced", 0, 0, CalculatedUsd: 0, ErrorCode: "preflight_cancelled")); }
            catch (Exception) { /* An uncertain SQL write leaves funds reserved. */ }
            throw;
        }

        (T Result, AiUsageCompletion Usage) response;
        try { response = await call(ct); }
        catch (Exception ex)
        {
            var code = ex is OperationCanceledException ? ct.IsCancellationRequested ? "provider_cancelled" : "provider_timeout" : "provider_error";
            try { await CompleteAsync(recorder, start, new("unknown", "unknown", ErrorCode: code)); }
            catch (Exception) { /* The dispatch marker already preserves unknown usage and its reservation. */ }
            throw;
        }
        // Retry persistence only. The external call is outside this retry loop.
        await CompleteAsync(recorder, start, response.Usage);
        return response.Result;
    }

    private static async Task CompleteAsync(IAiUsageRecorder recorder, AiUsageStart start, AiUsageCompletion completion)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await recorder.CompleteAsync(start.Context.TenantId, start.AttemptId, completion, timeout.Token); return; }
            catch (SqlException) when (attempt < 2) { await Task.Delay(50 * (attempt + 1)); }
        }
    }

    public static AiUsageCompletion Price(AiUsageStart start, long? inputTokens, long? outputTokens,
        long? cachedInputTokens = null, string? providerRequestId = null)
    {
        if (inputTokens is null || outputTokens is null || start.InputRateUsd is null || start.OutputRateUsd is null)
            return new("succeeded", "unknown", ErrorCode: "usage_missing", ProviderRequestId: providerRequestId);
        if (inputTokens < 0 || outputTokens < 0 || cachedInputTokens < 0 || cachedInputTokens > inputTokens)
            return new("succeeded", "unknown", ErrorCode: "usage_invalid", ProviderRequestId: providerRequestId);
        return new("succeeded", cachedInputTokens > 0 && start.CachedInputRateUsd is null ? "estimated" : "usage_priced",
            inputTokens, outputTokens, cachedInputTokens,
            AiUsagePricing.Calculate(inputTokens.Value, outputTokens.Value, start.InputRateUsd.Value,
                start.OutputRateUsd.Value, cachedInputTokens ?? 0, start.CachedInputRateUsd), ProviderRequestId: providerRequestId);
    }
}
