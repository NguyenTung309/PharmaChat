using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.KnowledgeBase;

public sealed class KbSuggestion : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public string ModuleCode { get; private set; } = string.Empty;
    public string Question { get; private set; } = string.Empty;
    public string SuggestedAnswer { get; private set; } = string.Empty;
    public int Frequency { get; private set; } = 1;
    public string Status { get; private set; } = "pending";
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    private KbSuggestion() { }

    public static KbSuggestion Create(Guid tenantId, string moduleCode, string question, string suggestedAnswer, int frequency)
    {
        return new KbSuggestion
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ModuleCode = moduleCode,
            Question = question,
            SuggestedAnswer = suggestedAnswer,
            Frequency = frequency,
            Status = "pending",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Approve(Guid reviewedBy)
    {
        Status = "approved";
        ReviewedBy = reviewedBy;
        ReviewedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void Reject(Guid reviewedBy)
    {
        Status = "rejected";
        ReviewedBy = reviewedBy;
        ReviewedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void UpdateContent(string question, string suggestedAnswer, string moduleCode)
    {
        Question = question;
        SuggestedAnswer = suggestedAnswer;
        ModuleCode = moduleCode;
        Touch();
    }
}
