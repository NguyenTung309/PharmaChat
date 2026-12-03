using PharmaChat.Domain.Agents;
namespace PharmaChat.Agents.Core.Rag;

public sealed record RagChunk(string KbVersionId, string ModuleCode, string Snippet, float Score, Guid? TenantId = null, Guid? GenerationId = null, int? ChunkIndex = null, string? EvidenceRef = null);

public sealed record RagRequest(
    Guid TenantId,
    string? KbModuleCode,
    string Query,
    int TopK = 5,
    IReadOnlyList<string>? KbModuleCodes = null, AiUsageContext? UsageContext = null)
{
    public IReadOnlyList<string> EffectiveModuleCodes =>
        KbModuleCodes is { Count: > 0 }
            ? KbModuleCodes
            : string.IsNullOrWhiteSpace(KbModuleCode) ? Array.Empty<string>() : [KbModuleCode];
}

public interface IRagRetriever
{
    Task<RagResult> RetrieveAsync(RagRequest request, CancellationToken ct = default);
}

public sealed class RagResult(string status, IEnumerable<RagChunk>? chunks = null) : List<RagChunk>(chunks ?? [])
{
    public string Status { get; } = status;
    public static RagResult Empty => new("no_hits");
    public static implicit operator RagResult(RagChunk[] chunks) => new(chunks.Length == 0 ? "no_hits" : "ok", chunks);
}
