using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using PharmaChat.Api.Endpoints;

namespace PharmaChat.Api.Services;

public sealed class CachedConversationMeta
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<CachedConversationMeta> _logger;

    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CachedConversationMeta(IDistributedCache cache, ILogger<CachedConversationMeta> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<ConversationDetailResponse?> GetDetailAsync(Guid conversationId, CancellationToken ct = default)
    {
        var cacheKey = $"conv:{conversationId}:detail";

        try
        {
            var cached = await _cache.GetStringAsync(cacheKey, ct).ConfigureAwait(false);
            if (cached is not null)
            {
                _logger.LogDebug("Conversation detail cache HIT for {ConversationId}", conversationId);
                return JsonSerializer.Deserialize<ConversationDetailResponse>(cached, JsonOptions);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis read failed for conversation detail");
        }

        return null;
    }

    public async Task SetDetailAsync(ConversationDetailResponse response, CancellationToken ct = default)
    {
        var cacheKey = $"conv:{response.Id}:detail";

        try
        {
            var json = JsonSerializer.Serialize(response, JsonOptions);
            await _cache.SetStringAsync(cacheKey, json, CacheOptions, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis write failed for conversation detail");
        }
    }

    public async Task InvalidateAsync(Guid conversationId, CancellationToken ct = default)
    {
        var cacheKey = $"conv:{conversationId}:detail";

        try
        {
            await _cache.RemoveAsync(cacheKey, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis cache invalidation failed for conversation {ConversationId}", conversationId);
        }
    }
}
