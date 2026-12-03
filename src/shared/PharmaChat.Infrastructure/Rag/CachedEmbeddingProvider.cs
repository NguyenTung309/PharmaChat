using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
namespace PharmaChat.Infrastructure.Rag;

public sealed class CachedEmbeddingProvider(IEmbeddingProvider inner, IMemoryCache cache,
    ILogger<CachedEmbeddingProvider> logger) : IEmbeddingProvider
{
    private readonly ConcurrentDictionary<string, Lazy<Task<EmbeddingResult>>> _inflight = new();
    public async Task<EmbeddingResult> EmbedAsync(EmbeddingRequest request, CancellationToken ct = default)
    {
        var key = $"embedding:{request.Context.TenantId:N}:{request.Generation.GenerationId:N}:{request.Generation.ConfigRevision}:{EmbeddingIdentity.Hash(request.Text)}";
        if (request.Context.Purpose == "provider_test") return await inner.EmbedAsync(request, ct);
        if (cache.TryGetValue(key, out EmbeddingResult? hit)) return hit! with { CacheHit = true, AttemptId = null };
        var pending = new Lazy<Task<EmbeddingResult>>(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var result = await inner.EmbedAsync(request, timeout.Token);
            cache.Set(key, result, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5), Size = 1 });
            logger.LogDebug("Embedding cached for tenant {TenantId}, generation {GenerationId}", request.Context.TenantId, request.Generation.GenerationId);
            return result;
        });
        var owner = _inflight.GetOrAdd(key, pending);
        if (ReferenceEquals(owner, pending)) _ = RemoveWhenFinishedAsync(key, owner);
        var value = await owner.Value.WaitAsync(ct);
        return ReferenceEquals(owner, pending) ? value : value with { CacheHit = true, AttemptId = null };
    }
    private async Task RemoveWhenFinishedAsync(string key, Lazy<Task<EmbeddingResult>> owner)
    {
        try { await owner.Value; } catch { }
        finally { _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<EmbeddingResult>>>(key, owner)); }
    }
}
