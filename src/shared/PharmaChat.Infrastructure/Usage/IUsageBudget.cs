namespace PharmaChat.Infrastructure.Usage;

public sealed record UsageMonth(decimal SpentUsd, decimal ReservedUsd, decimal CapUsd)
{
    public decimal RemainingUsd => Math.Max(0m, CapUsd - SpentUsd - ReservedUsd);
}

public interface IUsageBudget
{
    Task<bool> TryReserveAsync(Guid tenantId, string requestId, DateOnly monthUtc, decimal maximumUsd, CancellationToken ct = default);
    Task SettleAsync(Guid tenantId, string requestId, decimal actualUsd, bool estimated, CancellationToken ct = default);
    Task<UsageMonth> GetMonthAsync(Guid tenantId, DateOnly monthUtc, CancellationToken ct = default);
}
