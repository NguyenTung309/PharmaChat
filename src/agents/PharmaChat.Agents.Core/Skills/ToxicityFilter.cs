namespace PharmaChat.Agents.Core.Skills;

public sealed class ToxicityFilter
{
    private static readonly string[] BlockedPatterns = new[]
    {
        "chet", "giet", "doc hai", "phuong phap chua benh", "chua khoi",
        "dam bao hieu qua", "khong tac dung phu", "tien de"
    };

    public ToxicityResult Check(string text)
    {
        var normalizedText = text.ToLowerInvariant().Normalize();

        foreach (var pattern in BlockedPatterns)
        {
            if (normalizedText.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return new ToxicityResult(true, pattern);
            }
        }

        return new ToxicityResult(false, null);
    }
}

public sealed record ToxicityResult(bool IsBlocked, string? MatchedPattern);
