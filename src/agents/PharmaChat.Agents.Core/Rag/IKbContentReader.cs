namespace PharmaChat.Agents.Core.Rag;

public sealed record KbActiveContent(string KbVersionId, string ModuleCode, string ContentMd);

public interface IKbContentReader
{
    Task<IReadOnlyList<KbActiveContent>> GetActiveContentAsync(Guid tenantId, IReadOnlyCollection<string>? moduleCodes, CancellationToken ct = default);
}
