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

    public Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken ct = default)
        => CheckCollectionAsync(collection,vectorSize,true,ct);
    public async Task DropCollectionAsync(string collection, CancellationToken ct = default)
    {
        using var response=await _httpClientFactory.CreateClient("qdrant").DeleteAsync($"/collections/{collection}",ct);
        if(response.StatusCode!=System.Net.HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }
    public Task ValidateCollectionAsync(string collection, int vectorSize, CancellationToken ct = default)
        => CheckCollectionAsync(collection,vectorSize,false,ct);
    private async Task CheckCollectionAsync(string collection,int vectorSize,bool createIfMissing,CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("qdrant");
        using var getResp = await client.GetAsync($"/collections/{collection}", ct).ConfigureAwait(false);
        if (getResp.IsSuccessStatusCode)
        {
            using var metadata = JsonDocument.Parse(await getResp.Content.ReadAsStringAsync(ct));
            var vectors = metadata.RootElement.GetProperty("result").GetProperty("config").GetProperty("params").GetProperty("vectors");
            if (vectors.GetProperty("size").GetInt32() != vectorSize || vectors.GetProperty("distance").GetString() != "Cosine")
                throw new InvalidOperationException("Vector collection dimension or distance mismatch.");
            return;
        }
        if (getResp.StatusCode != System.Net.HttpStatusCode.NotFound) getResp.EnsureSuccessStatusCode();
        if(!createIfMissing) throw new InvalidOperationException("Verified vector collection unavailable.");

        var payload = new { vectors = new { size = vectorSize, distance = "Cosine" } };
        var createResp = await client.PutAsJsonAsync($"/collections/{collection}", payload, ct).ConfigureAwait(false);
        createResp.EnsureSuccessStatusCode();
        LogCollectionCreated(_logger, collection, vectorSize);
    }

    public async Task<IReadOnlyList<VectorMatch>> ReadPointsAsync(string collection, IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        using var response = await _httpClientFactory.CreateClient("qdrant").PostAsJsonAsync($"/collections/{collection}/points",
            new { ids, with_payload = true, with_vector = false }, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<SearchResponse>(cancellationToken: ct);
        return result?.Result?.Select(r => new VectorMatch(r.Id,0,r.Payload ?? new Dictionary<string,string>())).ToArray() ?? [];
    }

    public Task<long> CountAsync(string collection, CancellationToken ct = default) => CountPointsAsync(collection,null,ct);
    public Task<long> CountAsync(string collection, IReadOnlyList<VectorMetadataFilter> filters, CancellationToken ct = default) => CountPointsAsync(collection,filters,ct);
    private async Task<long> CountPointsAsync(string collection,IReadOnlyList<VectorMetadataFilter>? filters,CancellationToken ct)
    {
        using var response = await _httpClientFactory.CreateClient("qdrant").PostAsJsonAsync($"/collections/{collection}/points/count",new { exact=true, filter=BuildFilter(filters) },ct);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.GetProperty("result").GetProperty("count").GetInt64();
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
        var response = await client.PutAsJsonAsync($"/collections/{collection}/points?wait=true", payload, ct).ConfigureAwait(false);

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
        var result = JsonSerializer.Deserialize<SearchResponse>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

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
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points/delete?wait=true", deleteRequest, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        LogDeleted(_logger, collection, ids.Count());
    }

    public async Task DeleteByFilterAsync(string collection, IReadOnlyList<VectorMetadataFilter> filters, CancellationToken ct = default)
    {
        var deleteRequest = new { filter = BuildFilter(filters) };
        var client = _httpClientFactory.CreateClient("qdrant");
        var response = await client.PostAsJsonAsync($"/collections/{collection}/points/delete?wait=true", deleteRequest, ct).ConfigureAwait(false);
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
