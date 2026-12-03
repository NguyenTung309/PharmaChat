using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Endpoints;

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobs(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/jobs/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var tenant = Guid.Parse(user.FindFirst("tenant_id")!.Value);
            var job = await db.BackgroundJobs.AsNoTracking().Where(j => j.Id == id && j.TenantId == tenant)
                .Select(j => new
                {
                    j.Id,
                    j.Kind,
                    j.Status,
                    j.Attempts,
                    j.MaxAttempts,
                    j.NextRunAt,
                    j.ProgressPhase,
                    j.CompletedCount,
                    j.TotalCount,
                    j.ErrorCode,
                    j.CreatedAt,
                    j.UpdatedAt
                }).SingleOrDefaultAsync(ct);
            return job is null ? Results.NotFound() : Results.Ok(job);
        }).WithTags("Jobs").RequireAuthorization("staff");
        return app;
    }
}
