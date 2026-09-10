namespace PharmaChat.Agents.Core.Rag;

public sealed record RagChunk(string KbVersionId, string ModuleCode, string Snippet, float Score);

public sealed record RagRequest(
    Guid TenantId,
    string? KbModuleCode,
    string Query,
    int TopK = 5,
    IReadOnlyList<string>? KbModuleCodes = null)
{
    public IReadOnlyList<string> EffectiveModuleCodes =>
        KbModuleCodes is { Count: > 0 }
            ? KbModuleCodes
            : string.IsNullOrWhiteSpace(KbModuleCode) ? Array.Empty<string>() : [KbModuleCode];
}

public interface IRagRetriever
{
    Task<IReadOnlyList<RagChunk>> RetrieveAsync(RagRequest request, CancellationToken ct = default);
}
