namespace PharmaChat.Domain.KnowledgeBase;

using PharmaChat.Domain.Common;

public sealed class KbVersion : BaseEntity
{
    public Guid KbModuleId { get; private set; }
    public int Version { get; private set; }
    public string ContentMd { get; private set; } = string.Empty;
    public string? EmbeddingJson { get; private set; }
    public decimal? AccuracyScore { get; private set; }
    public string Status { get; private set; } = "draft";
    public DateTimeOffset? DeployedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public Guid? UpdatedBy { get; private set; }
    public Guid? SourceVersionId { get; private set; }
    public string? SourceChecksum { get; private set; }
    public Guid? BaseVersionId { get; private set; }
    public string? ContentChecksum { get; private set; }
    public string? IngestionStatus { get; private set; }
    public Guid? IngestionJobId { get; private set; }
    public string? IngestionErrorCode { get; private set; }
    public Guid? PublishJobId { get; private set; }
    public bool CanEdit => PublishJobId is null && Status == "draft" && DeployedAt is null && IngestionStatus is not ("pending" or "failed");

    private KbVersion() { }

    public static KbVersion Create(Guid kbModuleId, int version, string contentMd, Guid? createdBy = null, Guid? id = null,
        Guid? sourceVersionId = null, string? sourceChecksum = null, Guid? baseVersionId = null)
    {
        return new KbVersion
        {
            Id = id ?? Guid.NewGuid(),
            KbModuleId = kbModuleId,
            Version = version,
            ContentMd = contentMd,
            CreatedBy = createdBy,
            SourceVersionId = sourceVersionId,
            SourceChecksum = sourceChecksum,
            BaseVersionId = baseVersionId,
            Status = "draft",
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void LockPublish(Guid jobId)
    {
        if (!CanEdit || jobId == Guid.Empty) throw new InvalidOperationException("Version cannot publish.");
        PublishJobId = jobId;
    }

    public bool CanRestore => PublishJobId is null && DeployedAt is not null && Status == "archived" && IngestionStatus is not ("pending" or "failed");

    public void LockRestore(Guid jobId)
    {
        if (!CanRestore || jobId == Guid.Empty) throw new InvalidOperationException("Version cannot restore.");
        PublishJobId = jobId;
    }

    public void UpdateContent(string contentMd, Guid? actor = null)
    {
        if (!CanEdit) throw new InvalidOperationException("Version is immutable or ingestion is incomplete.");
        ContentMd = contentMd;
        ContentChecksum = Checksum(contentMd);
        UpdatedBy = actor;
        Touch();
    }

    public void BeginIngestion(Guid jobId)
    {
        if (!CanEdit || jobId == Guid.Empty) throw new InvalidOperationException("Version cannot ingest a document.");
        IngestionJobId = jobId;
        IngestionStatus = "pending";
        Touch();
    }

    public void CompleteIngestion(string content, string checksum)
    {
        if (IngestionStatus != "pending" || DeployedAt is not null || Status != "draft")
            throw new InvalidOperationException("Version cannot complete ingestion.");
        ContentMd = content;
        ContentChecksum = checksum;
        IngestionStatus = "ready";
        IngestionErrorCode = null;
        Touch();
    }

    public void FailIngestion(string code)
    {
        if (IngestionStatus != "pending") return;
        IngestionStatus = "failed";
        IngestionErrorCode = code;
        Touch();
    }

    private static string Checksum(string content) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    public void Deploy()
    {
        if (IngestionStatus is "pending" or "failed") throw new InvalidOperationException("Ingestion is incomplete.");
        Status = "deployed";
        DeployedAt = DateTimeOffset.UtcNow;
    }

    public void Archive()
    {
        Status = "archived";
    }

    public void SetEmbedding(string embeddingJson)
    {
        EmbeddingJson = embeddingJson;
    }

    public void SetAccuracyScore(decimal score)
    {
        AccuracyScore = score;
    }
}
