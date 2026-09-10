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

    private KbVersion() { }

    public static KbVersion Create(Guid kbModuleId, int version, string contentMd, Guid? createdBy = null)
    {
        return new KbVersion
        {
            Id = Guid.NewGuid(),
            KbModuleId = kbModuleId,
            Version = version,
            ContentMd = contentMd,
            CreatedBy = createdBy,
            Status = "draft",
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void UpdateContent(string contentMd)
    {
        ContentMd = contentMd;
        Status = "draft";
    }

    public void Deploy()
    {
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
