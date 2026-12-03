using System.Text.Json;
using Microsoft.Data.SqlClient;
using PharmaChat.Domain.Jobs;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Infrastructure.Rag;
using PharmaChat.Infrastructure.Kb;

namespace PharmaChat.Api.Services.Jobs;

public sealed record EmbeddingReindexPayload(string ProfileId,string ConfigRevision,Guid? ExpectedGenerationId,string SourceHash);

public sealed class EmbeddingReindexJobHandler(SqlEmbeddingGenerationStore generations,AiRuntimeConfiguration runtime,
    KbDeployService deploy,IVectorStore vectors,IAiProviderTester tester,IAgentProviderGateway agent) : IJobHandler
{
    public string Kind=>"embedding_reindex";
    public async Task HandleAsync(BackgroundJob job,JobExecutionContext context,CancellationToken ct)
    {
        if(await generations.IsOperationAppliedAsync(job.TenantId,job.Id,ct)) return;
        var payload=JsonSerializer.Deserialize<EmbeddingReindexPayload>(job.PayloadJson)
            ?? throw new JobFailureException("generation_profile_unavailable",false);
        if(!runtime.EmbeddingProfiles.TryGetValue(payload.ProfileId,out var profile) || !profile.IsReady
            || EmbeddingIdentity.Fingerprint(profile)!=payload.ConfigRevision)
            throw new JobFailureException("generation_profile_unavailable",false);
        var source=await generations.CaptureAsync(job.TenantId,ct);
        if(source.SourceHash!=payload.SourceHash || source.Active?.GenerationId!=payload.ExpectedGenerationId)
            throw new JobFailureException("generation_source_changed",false);
        var candidate=new EmbeddingGenerationSnapshot(job.Id,payload.ProfileId,$"kb_{job.TenantId:N}_{job.Id:N}_{job.Fence}",profile.Dimension,payload.ConfigRevision);
        var total=source.Sources.Sum(s=>KbDeployService.ChunkContent(s.ContentMd).Count); var completed=0;
        await context.ReportProgressAsync("checking_providers",0,total,ct);
        await CheckProfilesAsync(source.Active,candidate,ct);
        try
        {
            var local=await tester.TestAsync(job.TenantId,"embedding",payload.ProfileId,ct);
            var remote=await agent.TestProviderAsync(job.TenantId,"embedding",payload.ProfileId,ct);
            if(local.ConfigRevision!=payload.ConfigRevision || remote.ConfigRevision!=payload.ConfigRevision
                || local.Host!="api" || remote.Host!="agent" || local.AttemptId==Guid.Empty || remote.AttemptId==Guid.Empty)
                throw new JobFailureException("generation_profile_unavailable",false);
            var manifests=new Dictionary<Guid,IReadOnlyList<string>>();
            await vectors.EnsureCollectionAsync(candidate.Collection,candidate.Dimension,ct);
            foreach(var s in source.Sources)
            {
                await context.ReportProgressAsync("embedding",completed,total,ct);
                manifests[s.VersionId]=await deploy.BuildAsync(s.VersionId,s.ContentMd,s.ModuleCode,
                    new AiUsageContext(job.TenantId,job.Id,"embedding_reindex",JobId:job.Id,AttemptNumber:job.Attempts),candidate,ct,
                    async _=>await context.ReportProgressAsync("embedding",++completed,total,ct));
            }
            await context.ReportProgressAsync("verifying",completed,total,ct);
            if(await vectors.CountAsync(candidate.Collection,ct)!=total) throw new JobFailureException("generation_verification_failed",false);
            foreach(var s in source.Sources)
            {
                var chunks=KbDeployService.ChunkContent(s.ContentMd);
                for(var offset=0;offset<chunks.Count;offset+=128)
                {
                    var ids=Enumerable.Range(offset,Math.Min(128,chunks.Count-offset)).Select(i=>KbDeployService.ChunkPointId(s.VersionId,i)).ToArray();
                    var points=await vectors.ReadPointsAsync(candidate.Collection,ids,ct);
                    if(points.Count!=ids.Length || points.Select(p=>p.Id).Distinct().Count()!=ids.Length) throw new JobFailureException("generation_verification_failed",false);
                    foreach(var p in points)
                    {
                        var m=p.Metadata;
                        if(!ids.Contains(p.Id) || m.GetValueOrDefault("tenant_id")!=job.TenantId.ToString()
                            || m.GetValueOrDefault("generation_id")!=candidate.GenerationId.ToString()
                            || m.GetValueOrDefault("kb_version_id")!=s.VersionId.ToString() || m.GetValueOrDefault("module_code")!=s.ModuleCode
                            || !int.TryParse(m.GetValueOrDefault("chunk_index"),out var index) || index<offset || index>=offset+ids.Length
                            || p.Id!=KbDeployService.ChunkPointId(s.VersionId,index) || m.GetValueOrDefault("snippet")!=chunks[index]
                            || m.GetValueOrDefault("chunk_hash")!=manifests[s.VersionId][index])
                            throw new JobFailureException("generation_verification_failed",false);
                    }
                }
            }
            await vectors.ValidateCollectionAsync(candidate.Collection,candidate.Dimension,ct);
            await CheckProfilesAsync(source.Active,candidate,ct);
            await context.ReportProgressAsync("activating",completed,total,ct);
            if(!await generations.ActivateAsync(job.TenantId,job.Id,job.Fence,source,candidate,manifests,ct))
                throw new JobFailureException("generation_activation_conflict",false);
            // Old collections remain available to readers that already captured their generation.
            await context.ReportProgressAsync("completed",completed,total,ct);
        }
        catch(SqlException)
        {
            if(await generations.IsOperationAppliedAsync(job.TenantId,job.Id,ct)) return;
            throw new JobFailureException("usage_persistence_failed",false);
        }
        catch(EmbeddingDimensionException) { throw new JobFailureException("generation_verification_failed",false); }
    }

    private async Task CheckProfilesAsync(EmbeddingGenerationSnapshot? active,EmbeddingGenerationSnapshot candidate,CancellationToken ct)
    {
        var remote=await agent.GetRuntimeStatusAsync(ct);
        foreach(var generation in new[]{active,candidate}.OfType<EmbeddingGenerationSnapshot>())
        {
            if(!runtime.EmbeddingProfiles.TryGetValue(generation.ProfileId,out var local) || !local.IsReady
                || EmbeddingIdentity.Fingerprint(local)!=generation.ConfigRevision || remote is null
                || !remote.EmbeddingProfiles.TryGetValue(generation.ProfileId,out var p) || p.Status!="ready"
                || p.VectorRevision!=generation.ConfigRevision || p.Dimension!=generation.Dimension)
                throw new JobFailureException("generation_profile_unavailable",false);
        }
    }
}
