using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PharmaChat.Infrastructure.Usage;

namespace PharmaChat.Agents.Core.Skills;

public sealed class CostTrackerOptions
{
    public const string SectionName = "CostTracker";
    public decimal MonthlyCapUsd { get; set; } = 200m;
    public decimal AlertThreshold { get; set; } = .8m;
    public Dictionary<string, decimal> TenantCaps { get; set; } = new();

    public static CostTrackerOptions FromRuntime(PharmaChat.Infrastructure.Configuration.AiRuntimeConfiguration runtime) => new()
    {
        MonthlyCapUsd = runtime.MonthlyCapUsd,
        AlertThreshold = runtime.AlertThreshold,
        TenantCaps = runtime.TenantCaps.ToDictionary(p => p.Key, p => p.Value)
    };
}

public sealed class CostTracker(IUsageBudget budget, IOptions<CostTrackerOptions> options, ILogger<CostTracker> logger)
{
    public Task<UsageMonth> GetMonthAsync(Guid tenantId, CancellationToken ct = default)
        => budget.GetMonthAsync(tenantId, DateOnly.FromDateTime(DateTime.UtcNow), ct);

    public async Task<decimal> GetMonthlyCostAsync(Guid tenantId, CancellationToken ct = default)
        => (await GetMonthAsync(tenantId, ct)).SpentUsd;

    public Task<bool> TryReserveAsync(Guid tenantId, string requestId, decimal maximumUsd, CancellationToken ct = default)
        => budget.TryReserveAsync(tenantId, requestId, DateOnly.FromDateTime(DateTime.UtcNow), maximumUsd, ct);

    public async Task SettleAsync(Guid tenantId, string requestId, decimal actualUsd, bool estimated, CancellationToken ct = default)
    {
        await budget.SettleAsync(tenantId, requestId, actualUsd, estimated, ct);
        var month = await GetMonthAsync(tenantId, ct);
        if (month.SpentUsd + month.ReservedUsd >= month.CapUsd * options.Value.AlertThreshold)
            logger.LogWarning("LLM budget alert for tenant {TenantId}: spent={Spent}, reserved={Reserved}, cap={Cap}",
                tenantId, month.SpentUsd, month.ReservedUsd, month.CapUsd);
    }

    public async Task<bool> IsCostCapReachedAsync(Guid tenantId, CancellationToken ct = default)
        => (await GetMonthAsync(tenantId, ct)).RemainingUsd <= 0;

    public async Task<decimal> GetRemainingBudgetAsync(Guid tenantId, CancellationToken ct = default)
        => (await GetMonthAsync(tenantId, ct)).RemainingUsd;

    public decimal GetCap(Guid tenantId) => options.Value.TenantCaps.GetValueOrDefault(tenantId.ToString(), options.Value.MonthlyCapUsd);
}
