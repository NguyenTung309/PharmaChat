using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Infrastructure.Rag;

/// <summary>
/// Decorator: cache embedding results in-memory.
/// Key: SHA256(query text)[0..16], TTL: 5 minutes, MaxEntries: 2048.
/// Prevents cache stampede via Lazy per-key deduplication.
/// </summary>
public sealed class CachedEmbeddingProvider : IEmbeddingProvider
{
    private readonly IEmbeddingProvider _inner;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CachedEmbeddingProvider> _logger;
    private readonly ConcurrentDictionary<string, byte> _cacheKeys = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<ReadOnlyMemory<float>>>> _inflight = new();

    private const int MaxEntries = 2048;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    public int Dimension => _inner.Dimension;

    public CachedEmbeddingProvider(
        IEmbeddingProvider inner,
        IMemoryCache cache,
        ILogger<CachedEmbeddingProvider> logger)
    {
        _inner = inner;
        _cache = cache;
        _logger = logger;
    }

    public async Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken ct = default)
    {
        var cacheKey = ComputeCacheKey(text);

        if (_cache.TryGetValue(cacheKey, out ReadOnlyMemory<float> cached))
        {
            _logger.LogDebug("Embedding cache HIT for {TextPreview}", text[..Math.Min(40, text.Length)]);
            return cached;
        }

        // Stampede protection: only one in-flight request per unique key
        var lazy = _inflight.GetOrAdd(cacheKey,
            _ => new Lazy<Task<ReadOnlyMemory<float>>>(
                () => ComputeAndCacheAsync(text, cacheKey, ct)));

        try
        {
            return await lazy.Value.ConfigureAwait(false);
        }
        finally
        {
            _inflight.TryRemove(cacheKey, out _);
        }
    }

    private async Task<ReadOnlyMemory<float>> ComputeAndCacheAsync(string text, string cacheKey, CancellationToken ct)
    {
        var result = await _inner.EmbedAsync(text, ct).ConfigureAwait(false);

        if (_cacheKeys.Count >= MaxEntries)
        {
            var evictKey = _cacheKeys.Keys.FirstOrDefault();
            if (evictKey is not null)
            {
                _cacheKeys.TryRemove(evictKey, out _);
                _cache.Remove(evictKey);
            }
        }

        var cacheEntryOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheTtl,
            Size = 1
        };
        _cache.Set(cacheKey, result, cacheEntryOptions);
        _cacheKeys.TryAdd(cacheKey, 0);

        _logger.LogDebug("Embedding cache SET for {TextPreview}", text[..Math.Min(40, text.Length)]);
        return result;
    }

    private static string ComputeCacheKey(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash.AsSpan(0, 16));
    }
}