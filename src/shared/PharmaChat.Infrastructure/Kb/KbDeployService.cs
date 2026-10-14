using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Infrastructure.Kb;

public partial class KbDeployService(
    IEmbeddingProvider embedder,
    IVectorStore store,
    ILogger<KbDeployService> logger)
{
    public virtual async Task<int> EmbedAndUpsertAsync(Guid kbVersionId, string contentMd, string moduleCode, Guid tenantId, CancellationToken ct)
    {
        var chunks = ChunkContent(contentMd);
        if (chunks.Count == 0) return 0;

        var records = new List<VectorRecord>();
        var collection = "kb_versions";

        foreach (var (idx, chunk) in chunks.Select((c, i) => (i, c)))
        {
            ct.ThrowIfCancellationRequested();
            var embedding = await EmbedWithRetryAsync(chunk, ct).ConfigureAwait(false);
            records.Add(new VectorRecord(
                Id: ChunkPointId(kbVersionId, idx),
                Embedding: embedding,
                Metadata: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["tenant_id"] = tenantId.ToString(),
                    ["module_code"] = moduleCode,
                    ["kb_version_id"] = kbVersionId.ToString(),
                    ["chunk_index"] = idx.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["snippet"] = chunk,
                }));
        }

        await store.UpsertAsync(collection, records, ct).ConfigureAwait(false);
        LogDeployed(logger, moduleCode, kbVersionId, records.Count, collection);
        return records.Count;
    }

    internal static List<string> ChunkContent(string contentMd, int maxChunkChars = 1000)
    {
        if (string.IsNullOrWhiteSpace(contentMd)) return [];

        var chunks = new List<string>();
        var paragraphs = contentMd.Split(["\n\n", "\r\n\r\n"], StringSplitOptions.RemoveEmptyEntries);

        var current = new System.Text.StringBuilder();
        foreach (var para in paragraphs)
        {
            foreach (var piece in SplitOversized(para.Trim(), maxChunkChars))
            {
                if (current.Length + piece.Length > maxChunkChars && current.Length > 0)
                {
                    chunks.Add(current.ToString().Trim());
                    current.Clear();
                }
                current.AppendLine(piece);
            }
        }
        if (current.Length > 0)
            chunks.Add(current.ToString().Trim());

        return chunks;
    }

    private static IEnumerable<string> SplitOversized(string text, int maxChunkChars)
    {
        if (text.Length <= maxChunkChars)
        {
            if (text.Length > 0) yield return text;
            yield break;
        }

        var start = 0;
        while (start < text.Length)
        {
            var length = Math.Min(maxChunkChars, text.Length - start);
            if (start + length < text.Length)
            {
                var lastSpace = text.LastIndexOf(' ', start + length - 1, length);
                if (lastSpace > start) length = lastSpace - start;
            }

            var piece = text.Substring(start, length).Trim();
            if (piece.Length > 0) yield return piece;
            start += length;
        }
    }

    public virtual async Task DeleteVectorsAsync(Guid kbVersionId, CancellationToken ct)
    {
        var filters = new List<VectorMetadataFilter>
        {
            new("kb_version_id", [kbVersionId.ToString()])
        };
        await store.DeleteByFilterAsync("kb_versions", filters, ct).ConfigureAwait(false);
        LogDeleted(logger, kbVersionId);
    }

    internal static string ChunkPointId(Guid versionId, int chunkIndex)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{versionId:N}:{chunkIndex}"));
        return new Guid(bytes.AsSpan(0, 16)).ToString();
    }

    private async Task<ReadOnlyMemory<float>> EmbedWithRetryAsync(string text, CancellationToken ct)
    {
        const int maxAttempts = 4;
        var baseDelay = TimeSpan.FromSeconds(8);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await embedder.EmbedAsync(text, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is not OperationCanceledException)
            {
                LogEmbedRetry(logger, attempt, maxAttempts, ex.Message);
                await Task.Delay(baseDelay * attempt, ct).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(EventId = 8001, Level = LogLevel.Information, Message = "KB deploy: {Module} v{Version} -> {ChunkCount} chunks into {Collection}")]
    private static partial void LogDeployed(ILogger logger, string module, Guid version, int chunkCount, string collection);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Warning, Message = "KB embed retry (attempt {Attempt}/{MaxAttempts}): {Reason}")]
    private static partial void LogEmbedRetry(ILogger logger, int attempt, int maxAttempts, string reason);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Information, Message = "KB delete vectors: versionId={VersionId}")]
    private static partial void LogDeleted(ILogger logger, Guid versionId);
}
