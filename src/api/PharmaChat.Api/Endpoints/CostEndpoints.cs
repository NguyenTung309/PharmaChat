using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Api.Endpoints;

public static class CostEndpoints
{
    public static IEndpointRouteBuilder MapCost(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/costs").WithTags("Costs").RequireAuthorization(new AuthorizeAttribute { Policy = "staff" });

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

        var report = await cost.GetMonthAsync(tenantId);
        return Results.Ok(new
        {
            tenantId,
            month = DateTime.UtcNow.ToString("yyyy-MM"),
            costUsd = report.SpentUsd,
            reservedUsd = report.ReservedUsd,
            capUsd = report.CapUsd,
            remainingUsd = report.RemainingUsd,
            isCapReached = report.RemainingUsd <= 0
        });
    }
}
