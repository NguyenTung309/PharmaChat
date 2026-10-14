using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Infrastructure.Rag;

public sealed partial class QdrantVectorStore : IVectorStore
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<QdrantVectorStore> _logger;

    public QdrantVectorStore(IHttpClientFactory httpClientFactory, ILogger<QdrantVectorStore> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient("qdrant");
        var getResp = await client.GetAsync($"/collections/{collection}", ct).ConfigureAwait(false);
        if (getResp.IsSuccessStatusCode) return;

        var payload = new { vectors = new { size = vectorSize, distance = "Cosine" } };
        var createResp = await client.PutAsJsonAsync($"/collections/{collection}", payload, ct).ConfigureAwait(false);
        createResp.EnsureSuccessStatusCode();
        LogCollectionCreated(_logger, collection, vectorSize);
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
        var client = _httpClientFactory.CreateClient("qdrant");
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points", payload, ct).ConfigureAwait(false);

        if ((int)response.StatusCode == 404)
        {
            LogRetryEnsure(_logger, collection);
            response = await client.PostAsJsonAsync($"/collections/{collection}/points", payload, ct).ConfigureAwait(false);
        }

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

        var client = _httpClientFactory.CreateClient("qdrant");
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points/search", searchRequest, ct).ConfigureAwait(false);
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
        var client = _httpClientFactory.CreateClient("qdrant");
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points/delete", deleteRequest, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        LogDeleted(_logger, collection, ids.Count());
    }

    public async Task DeleteByFilterAsync(string collection, IReadOnlyList<VectorMetadataFilter> filters, CancellationToken ct = default)
    {
        var deleteRequest = new { filter = BuildFilter(filters) };
        var client = _httpClientFactory.CreateClient("qdrant");
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points/delete", deleteRequest, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        LogFilterDeleted(_logger, collection, filters.Count);
    }

    private static object? BuildFilter(IReadOnlyList<VectorMetadataFilter>? filters)
    {
        if (filters is null || filters.Count == 0)
            return null;

        var must = filters.Select(f => f.Values.Count == 1
            ? (object)new
            {
                key = f.Field,
                match = new { value = f.Values[0] }
            }
            : new
            {
                key = f.Field,
                match = new { any = f.Values }
            }).ToList();

        return new { must };
    }

    [LoggerMessage(EventId = 9001, Level = LogLevel.Information, Message = "Qdrant upsert: collection={Collection}, count={Count}")]
    private static partial void LogUpserted(ILogger logger, string collection, int count);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Information, Message = "Qdrant delete: collection={Collection}, count={Count}")]
    private static partial void LogDeleted(ILogger logger, string collection, int count);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Information, Message = "Qdrant collection created: {Collection}, dim={VectorSize}")]
    private static partial void LogCollectionCreated(ILogger logger, string collection, int vectorSize);

    [LoggerMessage(EventId = 9004, Level = LogLevel.Warning, Message = "Qdrant collection {Collection} not found on upsert, retrying after ensure")]
    private static partial void LogRetryEnsure(ILogger logger, string collection);

    [LoggerMessage(EventId = 9005, Level = LogLevel.Information, Message = "Qdrant filter-delete: collection={Collection}, filterCount={FilterCount}")]
    private static partial void LogFilterDeleted(ILogger logger, string collection, int filterCount);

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
