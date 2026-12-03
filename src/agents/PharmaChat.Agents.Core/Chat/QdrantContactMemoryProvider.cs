using Microsoft.Extensions.Logging;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Rag;
namespace PharmaChat.Agents.Core.Chat;

public sealed class QdrantContactMemoryProvider(IVectorStore vectorStore,IEmbeddingProvider embedder,
    IActiveKbVersionResolver resolver,ILogger<QdrantContactMemoryProvider> logger) : IContactMemoryProvider
{
    public async Task<IReadOnlyList<string>> LoadFactsAsync(Guid tenantId,Guid contactId,string query,CancellationToken ct=default)
    {
        if(string.IsNullOrWhiteSpace(query)) return [];
        try
        {
            var snapshot=await resolver.ResolveActiveSnapshotAsync(tenantId,null,ct);
            if(snapshot.Generation is not {} g) return [];
            // Memory vectors require generation provenance too. Never query the legacy contact_memories collection.
            var filters=new List<VectorMetadataFilter> {
                new("tenant_id",[tenantId.ToString()]),new("contact_id",[contactId.ToString()]),new("generation_id",[g.GenerationId.ToString()]),new("record_type",["contact_memory"]) };
            var vector=await embedder.EmbedAsync(new(query,new AiUsageContext(tenantId,Guid.NewGuid(),"rag_query"),g),ct);
            await vectorStore.ValidateCollectionAsync(g.Collection,g.Dimension,ct);
            var hits=await vectorStore.SearchAsync(g.Collection,vector.Vector,5,filters,ct);
            return hits.Where(h=>h.Metadata.GetValueOrDefault("tenant_id")==tenantId.ToString()
                && h.Metadata.GetValueOrDefault("contact_id")==contactId.ToString()
                && h.Metadata.GetValueOrDefault("generation_id")==g.GenerationId.ToString()
                && h.Metadata.GetValueOrDefault("record_type")=="contact_memory")
                .Select(h=>h.Metadata.GetValueOrDefault("content")).Where(s=>!string.IsNullOrWhiteSpace(s)).Cast<string>().ToArray();
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch(Exception) { logger.LogWarning("Contact vector memory unavailable for tenant {TenantId}",tenantId); return []; }
    }
}
