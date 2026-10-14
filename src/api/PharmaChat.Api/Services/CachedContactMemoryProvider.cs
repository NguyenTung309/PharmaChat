using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using PharmaChat.Agents.Core.Chat;

namespace PharmaChat.Api.Services;

/// <summary>
/// Wraps IContactMemoryProvider with Redis cache.
/// Key: pharmachat_cm:{tenant_id}:{contact_id}, TTL: 5 minutes.
/// </summary>
public sealed class CachedContactMemoryProvider : IContactMemoryProvider
{
    private readonly IContactMemoryProvider _inner;
    private readonly IDistributedCache _cache;
    private readonly ILogger<CachedContactMemoryProvider> _logger;

    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
    };

    public CachedContactMemoryProvider(
        IContactMemoryProvider inner,
        IDistributedCache cache,
        ILogger<CachedContactMemoryProvider> logger)
    {
        _inner = inner;
        _cache = cache;
        _logger = logger;
    }

    public async Task<IReadOnlyList<string>> LoadFactsAsync(Guid tenantId, Guid contactId, string query, CancellationToken ct = default)
    {
        var cacheKey = $"cm:{tenantId}:{contactId}";

        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, ct).ConfigureAwait(false);
            if (cached is not null)
            {
                _logger.LogDebug("Contact memory cache HIT for {ContactId}", contactId);
                var deserialized = JsonSerializer.Deserialize<List<string>>(cached);
                return deserialized ?? (IReadOnlyList<string>)Array.Empty<string>();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis read failed for contact memory, falling through to SQL/Qdrant");
        }

        var facts = await _inner.LoadFactsAsync(tenantId, contactId, query, ct).ConfigureAwait(false);

        try
        {
            var json = JsonSerializer.Serialize(facts);
            await _cache.SetStringAsync(cacheKey, json, CacheOptions, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis write failed for contact memory");
        }

        return facts;
    }
}
