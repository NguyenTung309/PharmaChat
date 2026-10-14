using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Endpoints;

public static class CostEndpoints
{
    public static IEndpointRouteBuilder MapCost(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/costs").WithTags("Costs").RequireAuthorization(new AuthorizeAttribute { Policy = "admin" });

        group.MapGet("/{tenantId:guid}", GetCostAsync);

        return app;
    }

    private static async Task<IResult> GetCostAsync(
        Guid tenantId,
        ClaimsPrincipal user,
        CostTracker cost)
    {
        var callerTenantId = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        // Only allow querying the caller's own tenant unless cross-tenant is needed later
        if (tenantId != callerTenantId)
            return Results.Forbid();

        var total = await cost.GetMonthlyCostAsync(tenantId);
        var cap = cost.GetCap(tenantId);
        var remaining = await cost.GetRemainingBudgetAsync(tenantId);
        var reached = await cost.IsCostCapReachedAsync(tenantId);
        return Results.Ok(new
        {
            tenantId,
            month = DateTime.UtcNow.ToString("yyyy-MM"),
            costUsd = total,
            capUsd = cap,
            remainingUsd = remaining,
            isCapReached = reached
        });
    }
}
