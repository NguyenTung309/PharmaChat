namespace PharmaChat.Infrastructure.Rag;

public sealed record VectorRecord(string Id, ReadOnlyMemory<float> Embedding, IReadOnlyDictionary<string, string> Metadata);

public sealed record VectorMatch(string Id, float Score, IReadOnlyDictionary<string, string> Metadata);

public sealed record VectorMetadataFilter(string Field, IReadOnlyList<string> Values);

public interface IVectorStore
{
    Task DropCollectionAsync(string collection, CancellationToken ct = default);
    Task<IReadOnlyList<VectorMatch>> ReadPointsAsync(string collection, IReadOnlyList<string> ids, CancellationToken ct = default);
    Task<long> CountAsync(string collection, CancellationToken ct = default);
    Task<long> CountAsync(string collection, IReadOnlyList<VectorMetadataFilter> filters, CancellationToken ct = default);
    Task EnsureCollectionAsync(string collection, int vectorSize, CancellationToken ct = default);
    Task ValidateCollectionAsync(string collection, int vectorSize, CancellationToken ct = default);
    Task UpsertAsync(string collection, IEnumerable<VectorRecord> records, CancellationToken ct = default);
    Task<IReadOnlyList<VectorMatch>> SearchAsync(
        string collection,
        ReadOnlyMemory<float> query,
        int topK,
        IReadOnlyList<VectorMetadataFilter>? filters = null,
        CancellationToken ct = default);
    Task DeleteAsync(string collection, IEnumerable<string> ids, CancellationToken ct = default);
    Task DeleteByFilterAsync(string collection, IReadOnlyList<VectorMetadataFilter> filters, CancellationToken ct = default);
}
