using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Infrastructure.Kb;

public partial class KbDeployService(
    IEmbeddingProvider embedder,
    IVectorStore store,
    ILogger<KbDeployService> logger,
    IActiveKbVersionResolver resolver)
{
    public virtual async Task<int> EmbedAndUpsertAsync(Guid kbVersionId, string contentMd, string moduleCode, Guid tenantId, CancellationToken ct)
    {
        var snapshot = await resolver.ResolveActiveSnapshotAsync(tenantId,null,ct);
        var generation = snapshot.Generation ?? throw new InvalidOperationException("Run developer reindex before publishing knowledge.");
        return (await BuildAsync(kbVersionId,contentMd,moduleCode,
            new PharmaChat.Domain.Agents.AiUsageContext(tenantId,Guid.NewGuid(),"kb_processing",KbVersionId:kbVersionId),generation,ct)).Count;
    }

    public async Task<IReadOnlyList<string>> BuildAsync(Guid version, string content, string module,
        PharmaChat.Domain.Agents.AiUsageContext context, EmbeddingGenerationSnapshot generation, CancellationToken ct, Func<int,Task>? progress = null)
    {
        await store.EnsureCollectionAsync(generation.Collection,generation.Dimension,ct);
        var chunks=ChunkContent(content); var hashes=new List<string>();
        foreach(var (chunk,index) in chunks.Select((text,i)=>(text,i)))
        {
            var result=await embedder.EmbedAsync(new(chunk,context with { KbVersionId=version },generation),ct);
            if (result.Vector.Length!=generation.Dimension) throw new EmbeddingDimensionException();
            var hash=EmbeddingIdentity.Hash(chunk); hashes.Add(hash);
            await store.UpsertAsync(generation.Collection,[new VectorRecord(ChunkPointId(version,index),result.Vector,
                new Dictionary<string,string> {
                    ["tenant_id"]=context.TenantId.ToString(), ["generation_id"]=generation.GenerationId.ToString(),
                    ["module_code"]=module,["kb_version_id"]=version.ToString(),["chunk_index"]=index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["snippet"]=chunk,["chunk_hash"]=hash })],ct);
            if(progress is not null) await progress(index+1);
        }
        logger.LogInformation("Indexed {Count} chunks into generation {GenerationId}", hashes.Count, generation.GenerationId);
        return hashes;
    }

    public static List<string> ChunkContent(string contentMd, int maxChunkChars = 1000)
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

    public static string ChunkPointId(Guid versionId, int chunkIndex)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{versionId:N}:{chunkIndex}"));
        return new Guid(bytes.AsSpan(0, 16)).ToString();
    }

}
