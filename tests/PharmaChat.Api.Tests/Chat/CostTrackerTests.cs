using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Tests.Chat;

public sealed class CostTrackerTests
{
    private static CostTracker CreateTracker(decimal cap = 100m, Dictionary<string, decimal>? tenantCaps = null)
    {
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var opts = new CostTrackerOptions { MonthlyCapUsd = cap, TenantCaps = tenantCaps ?? new() };
        return new CostTracker(cache, Options.Create(opts), Substitute.For<ILogger<CostTracker>>());
    }

    [Fact]
    public async Task GetMonthlyCost_Empty_ReturnsZero()
    {
        var tracker = CreateTracker();
        (await tracker.GetMonthlyCostAsync(Guid.NewGuid())).Should().Be(0m);
    }

    [Fact]
    public async Task RecordCost_Accumulates()
    {
        var tracker = CreateTracker();
        var tenantId = Guid.NewGuid();
        await tracker.RecordCostAsync(tenantId, 10m);
        await tracker.RecordCostAsync(tenantId, 20m);
        (await tracker.GetMonthlyCostAsync(tenantId)).Should().Be(30m);
    }

    [Fact]
    public async Task IsCostCapReached_BelowCap_ReturnsFalse()
    {
        var tracker = CreateTracker(cap: 100m);
        var tenantId = Guid.NewGuid();
        await tracker.RecordCostAsync(tenantId, 50m);
        (await tracker.IsCostCapReachedAsync(tenantId)).Should().BeFalse();
    }

    [Fact]
    public async Task IsCostCapReached_AtCap_ReturnsTrue()
    {
        var tracker = CreateTracker(cap: 100m);
        var tenantId = Guid.NewGuid();
        await tracker.RecordCostAsync(tenantId, 100m);
        (await tracker.IsCostCapReachedAsync(tenantId)).Should().BeTrue();
    }

    [Fact]
    public async Task GetRemainingBudget_Capped()
    {
        var tracker = CreateTracker(cap: 100m);
        var tenantId = Guid.NewGuid();
        await tracker.RecordCostAsync(tenantId, 80m);
        (await tracker.GetRemainingBudgetAsync(tenantId)).Should().Be(20m);
    }

    [Fact]
    public async Task GetRemainingBudget_NeverNegative()
    {
        var tracker = CreateTracker(cap: 100m);
        var tenantId = Guid.NewGuid();
        await tracker.RecordCostAsync(tenantId, 150m);
        (await tracker.GetRemainingBudgetAsync(tenantId)).Should().Be(0m);
    }

    [Fact]
    public async Task TenantCaps_OverridesDefault()
    {
        var tenantId = Guid.NewGuid();
        var tracker = CreateTracker(cap: 100m, tenantCaps: new() { [tenantId.ToString()] = 10m });
        await tracker.RecordCostAsync(tenantId, 10m);
        (await tracker.IsCostCapReachedAsync(tenantId)).Should().BeTrue();
        (await tracker.IsCostCapReachedAsync(Guid.NewGuid())).Should().BeFalse();
    }

    [Fact]
    public async Task Tenants_Isolated()
    {
        var tracker = CreateTracker();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await tracker.RecordCostAsync(a, 50m);
        (await tracker.GetMonthlyCostAsync(b)).Should().Be(0m);
    }

    [Fact]
    public void GetCap_PerTenant_ReturnsCorrect()
    {
        var tenantId = Guid.NewGuid();
        var tracker = CreateTracker(cap: 200m, tenantCaps: new() { [tenantId.ToString()] = 50m });
        tracker.GetCap(tenantId).Should().Be(50m);
        tracker.GetCap(Guid.NewGuid()).Should().Be(200m);
    }
}
