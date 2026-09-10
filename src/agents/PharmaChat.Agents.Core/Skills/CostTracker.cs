using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Agents.Core.Skills;

public sealed partial class CostTracker
{
    private readonly ConcurrentDictionary<Guid, decimal> _monthlyCosts = new();
    private readonly ILogger<CostTracker> _logger;
    private const decimal MonthlyCapUsd = 200m;
    private const decimal AlertThreshold = 0.8m;

    public CostTracker(ILogger<CostTracker> logger)
    {
        _logger = logger;
    }

    public decimal GetMonthlyCost(Guid tenantId)
    {
        return _monthlyCosts.GetOrAdd(tenantId, _ => 0m);
    }

    public void RecordCost(Guid tenantId, decimal costUsd)
    {
        var total = _monthlyCosts.AddOrUpdate(tenantId, costUsd, (_, current) => current + costUsd);

        if (total >= MonthlyCapUsd)
        {
            _logger.LogWarning("LLM cost cap reached for tenant {TenantId}: {Cost}", tenantId, total);
        }
        else if (total >= MonthlyCapUsd * AlertThreshold)
        {
            _logger.LogInformation("LLM cost alert for tenant {TenantId}: {Cost} (80% threshold)", tenantId, total);
        }
    }

    public bool IsCostCapReached(Guid tenantId)
    {
        return GetMonthlyCost(tenantId) >= MonthlyCapUsd;
    }

    public decimal GetRemainingBudget(Guid tenantId)
    {
        return Math.Max(0, MonthlyCapUsd - GetMonthlyCost(tenantId));
    }
}
