using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Infrastructure.Rag;

public sealed partial class QdrantVectorStore : IVectorStore
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<QdrantVectorStore> _logger;

    public QdrantVectorStore(string qdrantUrl, ILogger<QdrantVectorStore> logger)
    {
        _httpClient = new HttpClient { BaseAddress = new Uri(qdrantUrl) };
        _logger = logger;
    }

    public async Task UpsertAsync(string collection, IEnumerable<VectorRecord> records, CancellationToken ct = default)
    {
        var points = records.Select(r => new
        {
            id = r.Id,
            vector = r.Embedding.ToArray(),
            payload = r.Metadata
        }).ToList();

        var payload = new { points };
        var response = await _httpClient.PostAsJsonAsync($"/collections/{collection}/points", payload, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        LogUpserted(_logger, collection, points.Count);
    }

    public async Task<IReadOnlyList<VectorMatch>> SearchAsync(
        string collection,
        ReadOnlyMemory<float> query,
        int topK,
        IReadOnlyList<VectorMetadataFilter>? filters = null,
        CancellationToken ct = default)
    {
        var searchRequest = new
        {
            vector = query.ToArray(),
            limit = topK,
            with_payload = true,
            filter = BuildFilter(filters)
        };

        var response = await _httpClient.PostAsJsonAsync($"/collections/{collection}/points/search", searchRequest, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<SearchResponse>(json);

        return result?.Result?.Select(r => new VectorMatch(
            r.Id,
            r.Score,
            r.Payload ?? new Dictionary<string, string>()
        )).ToList() ?? new List<VectorMatch>();
    }

    public async Task DeleteAsync(string collection, IEnumerable<string> ids, CancellationToken ct = default)
    {
        var deleteRequest = new { points = ids.ToList() };
        var response = await _httpClient.PostAsJsonAsync($"/collections/{collection}/points/delete", deleteRequest, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        LogDeleted(_logger, collection, ids.Count());
    }

    private static object? BuildFilter(IReadOnlyList<VectorMetadataFilter>? filters)
    {
        if (filters is null || filters.Count == 0)
            return null;

        var must = filters.Select(f => new
        {
            key = f.Field,
            match = new { value = f.Values[0] }
        }).ToList();

        return new { must };
    }

    [LoggerMessage(EventId = 9001, Level = LogLevel.Information, Message = "Qdrant upsert: collection={Collection}, count={Count}")]
    private static partial void LogUpserted(ILogger logger, string collection, int count);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Information, Message = "Qdrant delete: collection={Collection}, count={Count}")]
    private static partial void LogDeleted(ILogger logger, string collection, int count);

    private sealed class SearchResponse
    {
        public List<SearchResult>? Result { get; set; }
    }

    private sealed class SearchResult
    {
        public string Id { get; set; } = string.Empty;
        public float Score { get; set; }
        public Dictionary<string, string>? Payload { get; set; }
    }
}
