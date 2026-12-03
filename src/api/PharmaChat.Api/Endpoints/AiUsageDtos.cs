namespace PharmaChat.Api.Endpoints;

public sealed record AiUsageReportQuery(DateTimeOffset From, DateTimeOffset To,
    string? Provider = null, string? Model = null, string? Purpose = null, string? Kind = null,
    string? Outcome = null, string? CostQuality = null, int Page = 1, int PageSize = 25);

public sealed record AiUsageSummary(string KnownUsd, string EstimatedUsd, string LegacyUsd, string TotalRecordedUsd,
    int ExternalCallCount, int PricedCallCount, int UnknownCostCount, int PendingCallCount,
    int LegacyRowCount, int LegacyUnknownCostCount, long InputTokens, long OutputTokens,
    int UnknownTokenCallCount, string? AveragePricedCallUsd);

public sealed record AiUsageDay(string Date, string KnownUsd, string EstimatedUsd, string LegacyUsd, int UnknownCostCount);
public sealed record AiUsageBreakdown(string Key, string Label, string KnownUsd, string EstimatedUsd,
    string LegacyUsd, int ExternalCallCount, int UnknownCostCount);
public sealed record AiUsageOption(string Id, string Label);
public sealed record AiUsageModelOption(string Id, string Provider, string Label);
public sealed record AiUsageFilterOptions(IReadOnlyList<AiUsageOption> Providers,
    IReadOnlyList<AiUsageModelOption> Models, IReadOnlyList<AiUsageOption> Purposes);
public sealed record AiUsageBudget(string Scope, string MonthUtc, string SpentUsd, string ReservedUsd,
    string CapUsd, string RemainingUsd);

// Internal aggregate projection shared by the report and focused aggregate checks.
public sealed record AiUsageAggregates(string Currency, string Timezone, DateTimeOffset AsOf,
    AiUsageSummary Summary, IReadOnlyList<AiUsageDay> Series, IReadOnlyList<AiUsageBreakdown> ByPurpose,
    IReadOnlyList<AiUsageBreakdown> ByModel, AiUsageFilterOptions FilterOptions, AiUsageBudget Budget, int Total);

public sealed record AiUsageReportDto(string Currency, string Timezone, DateTimeOffset AsOf,
    AiUsageSummary Summary, IReadOnlyList<AiUsageDay> Series, IReadOnlyList<AiUsageBreakdown> ByPurpose,
    IReadOnlyList<AiUsageBreakdown> ByModel, AiUsageFilterOptions FilterOptions, AiUsageBudget Budget,
    IReadOnlyList<AiUsageItem> Items, int Total, int Page, int PageSize);

public sealed record AiUsageSourceLink(string Kind, Guid Id, string Href);
public sealed record AiUsageItem(Guid AttemptId, Guid? LogicalOperationId, int? AttemptNumber,
    string Kind, string? Purpose, string Origin, string? Provider, string? Model, string? RuntimeHost,
    string? ConfigRevision, string? PricingRevision, Guid? EmbeddingGenerationId,
    Guid? ConversationId, Guid? MessageId, Guid? JobId, Guid? KbVersionId,
    string? BudgetRequestId, string? BudgetMaximumUsd,
    DateTimeOffset StartedAt, DateTimeOffset? DispatchStartedAt, DateTimeOffset? CompletedAt, DateTimeOffset UpdatedAt,
    string Outcome, string CostQuality, long? InputTokens, long? OutputTokens, long? CachedInputTokens,
    string? InputRateUsd, string? OutputRateUsd, string? CachedInputRateUsd, string? CalculatedUsd,
    string? ErrorCode, string? ProviderRequestId, string? LegacyRequestId, bool? LegacyIsEstimated,
    string SourceStatus, IReadOnlyList<AiUsageSourceLink> SourceLinks);
