using Microsoft.Extensions.Logging;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Rag;
namespace PharmaChat.Agents.Core.Rag;

public sealed class RagRetriever(IVectorStore store, IEmbeddingProvider embedder,
    IActiveKbVersionResolver resolver, ILogger<RagRetriever> logger) : IRagRetriever
{
    public async Task<RagResult> RetrieveAsync(RagRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Query)) return RagResult.Empty;
        try
        {
            var snapshot = await resolver.ResolveActiveSnapshotAsync(request.TenantId, request.EffectiveModuleCodes, ct);
            if (snapshot.ActiveVersionIds.Count == 0) return RagResult.Empty;
            if (snapshot.Generation is not { } generation || snapshot.Versions.Count != snapshot.ActiveVersionIds.Count) return new("unavailable");
            var context = request.UsageContext ?? new AiUsageContext(request.TenantId,Guid.NewGuid(),"rag_query");
            if (context.TenantId != request.TenantId) return new("unavailable");
            var vector = await embedder.EmbedAsync(new(request.Query,context with { Purpose="rag_query" },generation),ct);
            if (vector.Vector.Length != generation.Dimension) return new("unavailable");
            var result=new RagResult("ok");
            foreach(var location in snapshot.Versions.Values.GroupBy(v=>v.Collection??generation.Collection))
            {
            await store.ValidateCollectionAsync(location.Key,generation.Dimension,ct);
            var filters = new List<VectorMetadataFilter> {
                new("tenant_id",[request.TenantId.ToString()]),
                new("generation_id",[generation.GenerationId.ToString()]),
                new("kb_version_id",location.Select(v=>v.Id.ToString()).ToArray()) };
            if (request.EffectiveModuleCodes.Count>0) filters.Add(new("module_code",request.EffectiveModuleCodes));
            var hits=await store.SearchAsync(location.Key,vector.Vector,Math.Clamp(request.TopK,1,50),filters,ct);
            foreach(var hit in hits)
            {
                var m=hit.Metadata;
                if (!m.TryGetValue("tenant_id",out var tenant) || tenant!=request.TenantId.ToString()
                    || !m.TryGetValue("generation_id",out var gen) || gen!=generation.GenerationId.ToString()
                    || !m.TryGetValue("kb_version_id",out var version) || !Guid.TryParse(version,out var id)
                    || !snapshot.ActiveVersionIds.Contains(id) || !snapshot.Versions.TryGetValue(id,out var source)
                    || (source.Collection??generation.Collection)!=location.Key
                    || m.GetValueOrDefault("module_code")!=source.ModuleCode
                    || !int.TryParse(m.GetValueOrDefault("chunk_index"),out var index) || index<0 || index>=source.ChunkHashes.Count
                    || hit.Id!=PharmaChat.Infrastructure.Kb.KbDeployService.ChunkPointId(id,index)
                    || !m.TryGetValue("snippet",out var text) || EmbeddingIdentity.Hash(text)!=source.ChunkHashes[index]
                    || m.GetValueOrDefault("chunk_hash")!=source.ChunkHashes[index]) continue;
                result.Add(new(version,source.ModuleCode,text,hit.Score,request.TenantId,generation.GenerationId,index));
            }
            }
            var top=new RagResult("ok");
            top.AddRange(result.OrderByDescending(h=>h.Score).Take(Math.Clamp(request.TopK,1,50)));
            return top.Count==0 ? RagResult.Empty : top;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch(Exception)
        {
            logger.LogWarning("RAG unavailable for tenant {TenantId}",request.TenantId);
            return new("unavailable");
        }
    }
}
