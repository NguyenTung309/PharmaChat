using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Infrastructure.Rag;
namespace PharmaChat.Api.Services;

public sealed record KbPublishState(Guid JobId, string State);

public sealed class KbPublishService(AppDbContext db, ITenantAccessor tenant, SqlJobStore jobs,
    JobWakeSignal wake, IActiveKbVersionResolver generations, TimeProvider clock)
{
    public async Task<Dictionary<Guid,KbPublishState>> StatesAsync(IEnumerable<Guid> versions)
    {
        var ids=versions.ToArray();
        var states=await (from operation in db.KbPublishOperations.AsNoTracking()
            join job in db.BackgroundJobs.AsNoTracking() on operation.JobId equals job.Id
            where operation.TenantId==tenant.TenantId && job.TenantId==tenant.TenantId && ids.Contains(operation.VersionId)
            orderby operation.CreatedAt descending
            select new { operation.VersionId,job.Id,job.Status,job.ErrorCode,operation.AppliedAt }).ToListAsync();
        return states.GroupBy(x=>x.VersionId).ToDictionary(g=>g.Key,g=> {
            var latest=g.First();
            var state=latest.AppliedAt is not null ? "applied"
                : latest.Status=="failed" && latest.ErrorCode is "publish_conflict" or "publish_profile_unavailable" ? "needs_review" : latest.Status;
            return new KbPublishState(latest.Id,state);
        });
    }

    public async Task<Result<PublishVersionResponse>> EnqueueAsync(Guid versionId, PublishVersionRequest request,
        Guid? actor = null, CancellationToken ct = default, string action = "deploy")
    {
        if (action is not ("deploy" or "restore") || request.RequestId == Guid.Empty || request.ExpectedChecksum is not { Length:64 }
            || !request.ExpectedChecksum.All(char.IsAsciiHexDigit))
            return Result<PublishVersionResponse>.Fail("publish_invalid_request");
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = db.Database.IsSqlServer() ? await db.Database.BeginTransactionAsync(ct) : null;
            if (tx is not null)
            {
                var key=$"kb-publish:{tenant.TenantId:N}:{request.RequestId:N}";
                await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r INT; EXEC @r=sp_getapplock @Resource={key},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Publish lock unavailable',1;",ct);
            }
            var existing=await db.KbPublishOperations.AsNoTracking().SingleOrDefaultAsync(o=>o.TenantId==tenant.TenantId && o.RequestId==request.RequestId,ct);
            if(existing is not null)
            {
                if(existing.Action!=action || existing.VersionId!=versionId || existing.ExpectedActiveVersionId!=request.ExpectedActiveVersionId
                    || !existing.ContentChecksum.Equals(request.ExpectedChecksum,StringComparison.OrdinalIgnoreCase))
                    return Result<PublishVersionResponse>.Fail("publish_conflict");
                if(tx is not null) await tx.CommitAsync(ct);
                return Result<PublishVersionResponse>.Ok(new(existing.Id,existing.JobId,existing.VersionId));
            }
            // Serialize acceptance with edits and another request on the same draft.
            var version=tx is null ? await db.KbVersions.SingleOrDefaultAsync(v=>v.Id==versionId,ct)
                : await db.KbVersions.FromSqlInterpolated($"SELECT * FROM kb_versions WITH(UPDLOCK,HOLDLOCK) WHERE id={versionId}").SingleOrDefaultAsync(ct);
            var module=version is null ? null : tx is null ? await db.KbModules.SingleOrDefaultAsync(m=>m.Id==version.KbModuleId && m.TenantId==tenant.TenantId,ct)
                : await db.KbModules.FromSqlInterpolated($"SELECT * FROM kb_modules WITH(UPDLOCK,HOLDLOCK) WHERE id={version.KbModuleId}").SingleOrDefaultAsync(m=>m.TenantId==tenant.TenantId,ct);
            if(version is null || module is null || module.DeletedAt is not null || module.Status!="active" || version.DeletedAt is not null)
                return Result<PublishVersionResponse>.Fail("publish_invalid_request");
            if(!(action=="restore" ? version.CanRestore && module.ActiveVersionId!=version.Id : version.CanEdit)
                || string.IsNullOrWhiteSpace(version.ContentMd) || module.ActiveVersionId!=request.ExpectedActiveVersionId
                || !EmbeddingIdentity.Hash(version.ContentMd).Equals(request.ExpectedChecksum,StringComparison.OrdinalIgnoreCase))
                return Result<PublishVersionResponse>.Fail("publish_conflict");
            // Capture only SQL configuration; no paid provider calls in the request.
            var generation=(await generations.ResolveActiveSnapshotAsync(tenant.TenantId,null,ct)).Generation;
            if(generation is null) return Result<PublishVersionResponse>.Fail("publish_profile_unavailable");
            var operation=Guid.NewGuid();
            var job=jobs.Enqueue(tenant.TenantId,"kb_publish",request.RequestId.ToString("N"),JsonSerializer.Serialize(new KbPublishPayload(operation)));
            db.KbPublishOperations.Add(new KbPublishOperation {
                Id=operation,TenantId=tenant.TenantId,RequestId=request.RequestId,JobId=job.Id,VersionId=version.Id,Action=action,
                ModuleId=module.Id,ExpectedActiveVersionId=request.ExpectedActiveVersionId,ContentMd=version.ContentMd,
                ContentChecksum=EmbeddingIdentity.Hash(version.ContentMd),ModuleCode=module.Code,
                GenerationJson=JsonSerializer.Serialize(generation),ActorId=actor,CreatedAt=clock.GetUtcNow()
            });
            if(action=="restore") version.LockRestore(job.Id); else version.LockPublish(job.Id);
            await db.SaveChangesAsync(ct);
            if(tx is not null) await tx.CommitAsync(ct);
            wake.Pulse();
            return Result<PublishVersionResponse>.Ok(new(operation,job.Id,version.Id));
        });
    }
}
