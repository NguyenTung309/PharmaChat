using System.Text.Json;
using Microsoft.Data.SqlClient;
using PharmaChat.Domain.Agents;
using PharmaChat.Domain.Jobs;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Infrastructure.Rag;
namespace PharmaChat.Api.Services.Jobs;

public sealed record KbPublishPayload(Guid OperationId);

public sealed class KbPublishJobHandler(SqlEmbeddingGenerationStore generations, AiRuntimeConfiguration runtime,
    KbDeployService deploy, IVectorStore vectors, IAgentProviderGateway agent) : IJobHandler
{
    public string Kind => "kb_publish";
    public async Task HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct)
    {
        KbPublishPayload payload;
        try { payload=JsonSerializer.Deserialize<KbPublishPayload>(job.PayloadJson) ?? throw new JsonException(); }
        catch(JsonException) { throw new JobFailureException("publish_invalid_request",false); }
        var operation=await generations.ReadPublishAsync(job.TenantId,payload.OperationId,ct);
        if(job.Kind!=Kind || operation is null || operation.JobId!=job.Id)
            throw new JobFailureException("publish_invalid_request",false);
        // The applied marker commits with the pointer, manifest and audit; replay never bills again.
        if(operation.AppliedAt is not null) return;
        var generation=JsonSerializer.Deserialize<EmbeddingGenerationSnapshot>(operation.GenerationJson)
            ?? throw new JobFailureException("publish_invalid_request",false);
        try
        {
            await CheckProfileAsync(generation,ct);
            if((await generations.ResolveActiveSnapshotAsync(job.TenantId,null,ct)).Generation!=generation)
                throw new JobFailureException("publish_conflict",false);
            var chunks=KbDeployService.ChunkContent(operation.ContentMd);
            await context.ReportProgressAsync("preparing",0,chunks.Count,ct);
            if(!await generations.CanStagePublishAsync(operation,job.Fence,ct))
                throw new JobFailureException("publish_conflict",false);
            var collection=await generations.RegisterPublishArtifactAsync(operation,job.Fence,ct);
            if(collection is null) throw new JobLeaseLostException();
            var candidate=generation with { Collection=collection };
            var filters=new VectorMetadataFilter[] { new("tenant_id",[job.TenantId.ToString()]),new("generation_id",[generation.GenerationId.ToString()]),new("kb_version_id",[operation.VersionId.ToString()]) };
            await context.ReportProgressAsync("embedding",0,chunks.Count,ct);
            var hashes=await deploy.BuildAsync(operation.VersionId,operation.ContentMd,operation.ModuleCode,
                new AiUsageContext(job.TenantId,operation.Id,"kb_processing",JobId:job.Id,KbVersionId:operation.VersionId,AttemptNumber:job.Attempts),candidate,ct,
                completed=>context.ReportProgressAsync("embedding",completed,chunks.Count,ct));
            await context.ReportProgressAsync("verifying",chunks.Count,chunks.Count,ct);
            await vectors.ValidateCollectionAsync(candidate.Collection,candidate.Dimension,ct);
            if(hashes.Count!=chunks.Count || chunks.Count==0 || await vectors.CountAsync(candidate.Collection,filters,ct)!=chunks.Count)
                throw new JobFailureException("publish_verification_failed",false);
            for(var offset=0;offset<chunks.Count;offset+=128)
            {
                var ids=Enumerable.Range(offset,Math.Min(128,chunks.Count-offset)).Select(i=>KbDeployService.ChunkPointId(operation.VersionId,i)).ToArray();
                var points=await vectors.ReadPointsAsync(candidate.Collection,ids,ct);
                if(points.Count!=ids.Length || points.Select(p=>p.Id).Distinct().Count()!=ids.Length)
                    throw new JobFailureException("publish_verification_failed",false);
                foreach(var point in points)
                {
                    var m=point.Metadata;
                    if(!ids.Contains(point.Id) || m.GetValueOrDefault("tenant_id")!=job.TenantId.ToString()
                        || m.GetValueOrDefault("generation_id")!=generation.GenerationId.ToString()
                        || m.GetValueOrDefault("kb_version_id")!=operation.VersionId.ToString() || m.GetValueOrDefault("module_code")!=operation.ModuleCode
                        || !int.TryParse(m.GetValueOrDefault("chunk_index"),out var index) || index<offset || index>=offset+ids.Length
                        || point.Id!=KbDeployService.ChunkPointId(operation.VersionId,index) || m.GetValueOrDefault("snippet")!=chunks[index]
                        || m.GetValueOrDefault("chunk_hash")!=EmbeddingIdentity.Hash(chunks[index]) || hashes[index]!=EmbeddingIdentity.Hash(chunks[index]))
                        throw new JobFailureException("publish_verification_failed",false);
                }
            }
            await CheckProfileAsync(generation,ct);
            await context.ReportProgressAsync("activating",chunks.Count,chunks.Count,ct);
            if(!await generations.ActivatePublishAsync(operation,job.Fence,hashes,ct))
                throw new JobFailureException("publish_conflict",false);
            await context.ReportProgressAsync("completed",chunks.Count,chunks.Count,ct);
        }
        catch(SqlException)
        {
            if((await generations.ReadPublishAsync(job.TenantId,operation.Id,ct))?.AppliedAt is not null) return;
            throw new JobFailureException("usage_persistence_failed",false);
        }
        catch(EmbeddingDimensionException) { throw new JobFailureException("publish_verification_failed",false); }
        catch(HttpRequestException) { throw new JobFailureException("provider_unavailable",true); }
    }
    private async Task CheckProfileAsync(EmbeddingGenerationSnapshot generation,CancellationToken ct)
    {
        var remote=await agent.GetRuntimeStatusAsync(ct);
        if(!runtime.EmbeddingProfiles.TryGetValue(generation.ProfileId,out var local) || !local.IsReady
            || local.Dimension!=generation.Dimension || EmbeddingIdentity.Fingerprint(local)!=generation.ConfigRevision
            || remote is null || !remote.EmbeddingProfiles.TryGetValue(generation.ProfileId,out var profile)
            || profile.Status!="ready" || profile.Dimension!=generation.Dimension || profile.VectorRevision!=generation.ConfigRevision)
            throw new JobFailureException("publish_profile_unavailable",false);
    }
}
