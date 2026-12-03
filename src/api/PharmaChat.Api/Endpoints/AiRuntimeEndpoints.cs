using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Api.Services;
using PharmaChat.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Api.Endpoints;

public static class AiRuntimeEndpoints
{
    public static IEndpointRouteBuilder MapAiRuntime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/settings/ai-runtime", async (AiRuntimeConfiguration configuration,
            AgentGrpcClient agent, ITenantAccessor tenant, IActiveKbVersionResolver resolver, AppDbContext db, CancellationToken ct) =>
        {
            var local = AiRuntimeStatus.From(configuration);
            var remote = await agent.GetRuntimeStatusAsync(ct);
            var synchronized = remote is not null && local.ConfigRevision == remote.ConfigRevision
                && local.PricingRevision == remote.PricingRevision;
            EmbeddingGenerationSnapshot? active = null; var retrievalStatus="unavailable";
            try {
                var snapshot=await resolver.ResolveActiveSnapshotAsync(tenant.TenantId,null,ct);
                active=snapshot.Generation;
                retrievalStatus=snapshot.ActiveVersionIds.Count==0 ? "no_hits" : active is not null && snapshot.Versions.Count==snapshot.ActiveVersionIds.Count ? "verified" : "unavailable";
            } catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; } catch(Exception) { }
            var job=await db.BackgroundJobs.AsNoTracking().Where(j=>j.TenantId==tenant.TenantId && j.Kind=="embedding_reindex")
                .OrderByDescending(j=>j.CreatedAt).Select(j=>new { j.Id,j.Status }).FirstOrDefaultAsync(ct);
            var test=await db.AiProviderTests.AsNoTracking().Where(t=>t.TenantId==tenant.TenantId)
                .OrderByDescending(t=>t.TestedAt).FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                status = remote is null ? "unavailable" : synchronized && local.Status == "ready" && remote.Status == "ready" ? "ready" : "incomplete",
                configurationSource = "environment", currency = "USD", budgetScope = configuration.BudgetScope,
                api = local, agent = remote, synchronized,
                budget = new { monthlyCapUsd = configuration.TenantCaps.GetValueOrDefault(tenant.TenantId.ToString(), configuration.MonthlyCapUsd),
                    configuration.AlertThreshold, monthUtc = DateTime.UtcNow.ToString("yyyy-MM") },
                activeGeneration = active?.GenerationId.ToString(), activeProfileId = active?.ProfileId, activeDimension=active?.Dimension,
                activeVectorRevision=active?.ConfigRevision, retrievalStatus, jobId=job?.Id, jobStatus=job?.Status,
                lastProviderTestStatus = test is null ? "not_tested" : "succeeded", lastProviderTestAt = test?.TestedAt,
                lastProviderTestHost=test?.RuntimeHost, lastProviderTestTarget=test?.Target
            });
        }).RequireAuthorization("staff").WithTags("AI Runtime");
        return app;
    }
}
