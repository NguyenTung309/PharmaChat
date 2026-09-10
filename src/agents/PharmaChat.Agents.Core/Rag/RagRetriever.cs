using Microsoft.Extensions.Logging;

namespace PharmaChat.Agents.Core.Rag;

public sealed class RagRetriever : IRagRetriever
{
    private readonly Infrastructure.Rag.IVectorStore _store;
    private readonly Infrastructure.Rag.IEmbeddingProvider _embedder;
    private readonly ILogger<RagRetriever> _logger;

    public RagRetriever(
        Infrastructure.Rag.IVectorStore store,
        Infrastructure.Rag.IEmbeddingProvider embedder,
        ILogger<RagRetriever> logger)
    {
        _store = store;
        _embedder = embedder;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RagChunk>> RetrieveAsync(RagRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Query)) return Array.Empty<RagChunk>();

        try
        {
            var queryVec = await _embedder.EmbedAsync(request.Query, ct).ConfigureAwait(false);

            var filters = new List<Infrastructure.Rag.VectorMetadataFilter>
            {
                new("tenant_id", [request.TenantId.ToString()])
            };

            if (request.EffectiveModuleCodes.Count > 0)
                filters.Add(new Infrastructure.Rag.VectorMetadataFilter("module_code", request.EffectiveModuleCodes.ToArray()));

            var hits = await _store.SearchAsync("kb_versions", queryVec, request.TopK, filters, ct).ConfigureAwait(false);

            return hits.Select(h => new RagChunk(
                KbVersionId: h.Metadata.TryGetValue("kb_version_id", out var vid) ? vid : h.Id,
                ModuleCode: h.Metadata.TryGetValue("module_code", out var mc) ? mc : string.Empty,
                Snippet: h.Metadata.TryGetValue("snippet", out var s) ? s : string.Empty,
                Score: h.Score
            )).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RAG retrieve failed for tenant {TenantId}", request.TenantId);
            return Array.Empty<RagChunk>();
        }
    }
}
