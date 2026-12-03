using PharmaChat.Api.Services;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Endpoints;

public static class AiUsageEndpoints
{
    public static IEndpointRouteBuilder MapAiUsage(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ai-usage/report", async ([AsParameters] AiUsageReportQuery query,
            ITenantAccessor tenant, AiUsageQueryService reports, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await reports.GetReportAsync(tenant.TenantId, query, ct));
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { error = "Invalid reporting period, filter or pagination." });
            }
        }).RequireAuthorization("staff").WithTags("AI Usage");
        return app;
    }
}
