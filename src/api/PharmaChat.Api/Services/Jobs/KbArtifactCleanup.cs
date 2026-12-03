using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Api.Services.Jobs;

public sealed class KbArtifactCleanup(SqlEmbeddingGenerationStore store, IVectorStore vectors, ILogger<KbArtifactCleanup> logger)
{
    public async Task<bool> RunOnceAsync(CancellationToken ct = default)
    {
        var artifact=await store.ClaimArtifactCleanupAsync(ct);
        if(artifact is null) return false;
        var success=false;
        try
        {
            if(artifact.Collection!=SqlEmbeddingGenerationStore.PublishArtifactCollection(artifact.TenantId,artifact.OperationId,artifact.Fence))
                throw new InvalidOperationException("Unexpected staging collection.");
            await vectors.DropCollectionAsync(artifact.Collection,ct);
            success=true;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch(Exception) { logger.LogWarning("Retired KB staging cleanup unavailable; SQL will retry independently of publish"); }
        await store.FinishArtifactCleanupAsync(artifact,success,ct);
        return true;
    }
}
