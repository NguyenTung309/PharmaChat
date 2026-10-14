using Microsoft.Extensions.Logging;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Agents.Core.Chat;

public sealed class QdrantContactMemoryProvider : IContactMemoryProvider
{
    private readonly IVectorStore _vectorStore;
    private readonly IEmbeddingProvider _embedder;
    private readonly ILogger<QdrantContactMemoryProvider> _logger;

    public QdrantContactMemoryProvider(
        IVectorStore vectorStore,
        IEmbeddingProvider embedder,
        ILogger<QdrantContactMemoryProvider> logger)
    {
        _vectorStore = vectorStore;
        _embedder = embedder;
        _logger = logger;
    }

    public async Task<IReadOnlyList<string>> LoadFactsAsync(Guid tenantId, Guid contactId, string query, CancellationToken ct = default)
    {
        try
        {
            var filters = new List<VectorMetadataFilter>
            {
                new("tenant_id", [tenantId.ToString()]),
                new("contact_id", [contactId.ToString()])
            };

            // Embed the current user query so Qdrant returns memories ranked
            // by cosine relevance against what was just asked.
            // Falls back to a non-vectored tail load if embedding fails.
            ReadOnlyMemory<float> queryVector;
            if (!string.IsNullOrWhiteSpace(query))
            {
                try
                {
                    queryVector = await _embedder.EmbedAsync(query, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Contact memory embedding failed, falling back to recent memories");
                    queryVector = ReadOnlyMemory<float>.Empty;
                }
            }
            else
            {
                queryVector = ReadOnlyMemory<float>.Empty;
            }

            if (queryVector.IsEmpty)
            {
                // No query to rank by: fall back to recency — return empty so caller can fall back
                // to its own SQL path or ContactFacts shortcut.  Emitting a zero vector would make
                // Qdrant return near-arbitrary results.
                return Array.Empty<string>();
            }

            var hits = await _vectorStore.SearchAsync(
                "contact_memories", queryVector, topK: 5, filters, ct).ConfigureAwait(false);

            return hits
                .Where(h => h.Metadata.TryGetValue("content", out var content) && !string.IsNullOrEmpty(content))
                .Select(h => h.Metadata["content"])
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load contact memory for tenant {TenantId}, contact {ContactId}", tenantId, contactId);
            return Array.Empty<string>();
        }
    }
}
