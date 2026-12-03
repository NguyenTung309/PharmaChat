using PharmaChat.Domain.Agents;

namespace PharmaChat.Infrastructure.Usage;

public sealed record AiUsageStart(AiUsageContext Context, Guid AttemptId, int AttemptNumber,
    string Kind, string Provider, string Model, string RuntimeHost, string ConfigRevision,
    string PricingRevision, decimal? InputRateUsd, decimal? OutputRateUsd,
    decimal? CachedInputRateUsd = null, string? BudgetRequestId = null, decimal? BudgetMaximumUsd = null,
    Guid? EmbeddingGenerationId = null, DateTimeOffset? StartedAt = null);

public sealed record AiUsageCompletion(string Outcome, string CostQuality, long? InputTokens = null,
    long? OutputTokens = null, long? CachedInputTokens = null, decimal? CalculatedUsd = null,
    string? ErrorCode = null, string? ProviderRequestId = null);

public sealed class AiUsageConflictException() : InvalidOperationException("AI usage operation conflicts with its stored state.");
public sealed class AiBudgetExceededException() : InvalidOperationException("LLM budget unavailable.");
