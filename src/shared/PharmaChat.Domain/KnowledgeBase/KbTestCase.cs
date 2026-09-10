namespace PharmaChat.Domain.KnowledgeBase;

using PharmaChat.Domain.Common;

public sealed class KbTestCase : BaseEntity
{
    public Guid KbModuleId { get; private set; }
    public string Question { get; private set; } = string.Empty;
    public string ExpectedAnswer { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    private KbTestCase() { }

    public static KbTestCase Create(Guid kbModuleId, string question, string expectedAnswer)
    {
        return new KbTestCase
        {
            Id = Guid.NewGuid(),
            KbModuleId = kbModuleId,
            Question = question,
            ExpectedAnswer = expectedAnswer,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public void Deactivate()
    {
        IsActive = false;
    }
}
