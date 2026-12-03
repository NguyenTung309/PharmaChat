using System.Security.Cryptography;
using System.Text;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Configuration;

namespace PharmaChat.Infrastructure.Rag;

public sealed record EmbeddingGenerationSnapshot(Guid GenerationId, string ProfileId,
    string Collection, int Dimension, string ConfigRevision);
public sealed record ActiveKbVersion(Guid Id, string ModuleCode, string ContentHash,
    IReadOnlyList<string> ChunkHashes, string? Collection = null);
public sealed record ActiveKbSnapshot(IReadOnlyCollection<Guid> ActiveVersionIds,
    EmbeddingGenerationSnapshot? Generation)
{
    public IReadOnlyDictionary<Guid, ActiveKbVersion> Versions { get; init; } = new Dictionary<Guid, ActiveKbVersion>();
}
public interface IActiveKbVersionResolver
{
    Task<ActiveKbSnapshot> ResolveActiveSnapshotAsync(Guid tenantId,
        IReadOnlyCollection<string>? moduleCodes, CancellationToken ct = default);
}
public sealed record EmbeddingRequest(string Text, AiUsageContext Context, EmbeddingGenerationSnapshot Generation);
public sealed record EmbeddingResult(ReadOnlyMemory<float> Vector, bool CacheHit, Guid? AttemptId);
public sealed class EmbeddingDimensionException() : InvalidOperationException("Embedding response dimension or values invalid.");
public interface IEmbeddingProvider
{
    Task<EmbeddingResult> EmbedAsync(EmbeddingRequest request, CancellationToken ct = default);
}
public static class EmbeddingIdentity
{
    public const string Preprocessing = "paragraph-1000-v1";
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    // Credentials and prices never participate in vector identity.
    public static string Fingerprint(AiProviderConfiguration p) => Hash(
        $"{p.Provider}\n{p.BaseUrl.TrimEnd('/')}\n{p.Model}\n{p.Dimension}\n{Preprocessing}");
    public static EmbeddingGenerationSnapshot Probe(string profileId, AiProviderConfiguration profile) =>
        new(Guid.Empty, profileId, "provider_test", profile.Dimension, Fingerprint(profile));
}
