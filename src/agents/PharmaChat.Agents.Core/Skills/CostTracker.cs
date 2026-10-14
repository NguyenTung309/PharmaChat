using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PharmaChat.Agents.Core.Skills;

public sealed class CostTrackerOptions
{
    public const string SectionName = "CostTracker";
    public decimal MonthlyCapUsd { get; set; } = 200m;
    public decimal AlertThreshold { get; set; } = 0.8m;
    public Dictionary<string, decimal> TenantCaps { get; set; } = new();
}

public sealed partial class CostTracker
{
    private readonly IDistributedCache _cache;
    private readonly CostTrackerOptions _options;
    private readonly ILogger<CostTracker> _logger;

    public CostTracker(IDistributedCache cache, IOptions<CostTrackerOptions> options, ILogger<CostTracker> logger)
    {
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<decimal> GetMonthlyCostAsync(Guid tenantId, CancellationToken ct = default)
    {
        var key = BuildKey(tenantId);
        var raw = await _cache.GetStringAsync(key, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(raw)) return 0m;
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : 0m;
    }

    public async Task RecordCostAsync(Guid tenantId, decimal costUsd, CancellationToken ct = default)
    {
        if (costUsd <= 0) return;
        var key = BuildKey(tenantId);
        var raw = await _cache.GetStringAsync(key, ct).ConfigureAwait(false);
        var current = decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : 0m;
        var total = current + costUsd;
        await _cache.SetStringAsync(key, total.ToString(CultureInfo.InvariantCulture), BuildEntryOptions(), ct).ConfigureAwait(false);

        var cap = GetCap(tenantId);
        if (total >= cap)
            _logger.LogWarning("LLM cost cap reached for tenant {TenantId}: {Cost} >= {Cap}", tenantId, total, cap);
        else if (total >= cap * _options.AlertThreshold)
            _logger.LogInformation("LLM cost alert for tenant {TenantId}: {Cost} ({Pct:P0} of {Cap})", tenantId, total, total / cap, cap);
    }

    public async Task<bool> IsCostCapReachedAsync(Guid tenantId, CancellationToken ct = default)
    {
        var cost = await GetMonthlyCostAsync(tenantId, ct).ConfigureAwait(false);
        return cost >= GetCap(tenantId);
    }

    public async Task<decimal> GetRemainingBudgetAsync(Guid tenantId, CancellationToken ct = default)
    {
        var cost = await GetMonthlyCostAsync(tenantId, ct).ConfigureAwait(false);
        return Math.Max(0m, GetCap(tenantId) - cost);
    }

    public decimal GetCap(Guid tenantId)
    {
        if (_options.TenantCaps.TryGetValue(tenantId.ToString(), out var cap)) return cap;
        return _options.MonthlyCapUsd;
    }

    private static string BuildKey(Guid tenantId) =>
        $"cost:{tenantId}:{DateTime.UtcNow:yyyy-MM}";

    private static DistributedCacheEntryOptions BuildEntryOptions() => new()
    {
        // ~62 days: survives the current month plus a grace window before expiring
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(62)
    };
}
