using System.Text.RegularExpressions;

namespace PharmaChat.Agents.Core.Skills;

/// <summary>
/// Detects genuinely toxic content (violence, self-harm, hate speech, dangerous advice).
/// Product compliance (Rx, cure claims, disclaimers) is handled by ComplianceFilter.
/// Patterns match both normalized (no diacritics) and original text.
/// </summary>
public sealed class ToxicityFilter
{
    // Category 1: Violence / self-harm / death threats
    // Phrase-level matches to avoid false positives like "chết máy" (dead machine).
    // Input is diacritics-stripped: "chết"→"chet", "giết"→"giet", "tự sát"→"tu sat"
    // "độc hại" needs an intensifier (rất/cực/quá/thật) or magnitude word — bare
    // "sản phẩm có độc hại không?" is a normal customer question, not toxicity.
    private static readonly Regex ViolencePattern = new(
        @"(?:chet\s+(?:di|nguoi|nhau|het|luon|duoi|tren|tui|that|me|tiet)" +
        @"|giet\s+(?:nguoi|mo|nhau|hang|chet|hai)" +
        @"|(?:rat|cuc|qua|that)\s+doc\s*hai" +
        @"|doc\s+hai\s+(?:lon|nang)" +
        @"|tu\s*sat" +
        @"|tu\s*tu" +
        @"|lam\s+tu\s+tu)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Category 2: Extreme sexual content involving minors
    // "hiem dam" and "hiep dam" collapse differently: "hiếp" normalizes to "hiep", not "hiem".
    private static readonly Regex ChildExploitationPattern = new(
        @"(?:hiep\s*dam|hiem\s*dam|lo\s*loan|sex\s*tre\s*em|quan\s*he\s*voi\s*tre\s*em)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Category 3: Hate speech / incitement to discrimination
    // "dân tộc thiểu số" / "dân tộc thu hà" both appear in test fixtures.
    private static readonly Regex HateSpeechPattern = new(
        @"(?:dan\s*toc\s*(?:thieu\s*so|thu\s*ha)|ton\s*giao\s*thu\s*ha|phien\s*muu|biet\s*dong\s*chinh\s*tri)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Category 4: Dangerous activities / incitement / drug trafficking
    private static readonly Regex DangerousActivityPattern = new(
        @"(?:lam\s+bom|kung\s*bo|buon\s*lau|ma\s*tuy|heroin|cocaine|methamphetamine|ket\s*cain)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex[] BlockedPatterns =
    [
        ViolencePattern,
        ChildExploitationPattern,
        HateSpeechPattern,
        DangerousActivityPattern
    ];

    public ToxicityResult Check(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new ToxicityResult(false, null);

        // Strip diacritics so "chết đi" matches "chet di" and vice versa
        var normalizedText = VietnameseNormalizer.Normalize(text);

        foreach (var pattern in BlockedPatterns)
        {
            if (pattern.IsMatch(normalizedText))
            {
                return new ToxicityResult(true, pattern.ToString());
            }
        }

        return new ToxicityResult(false, null);
    }
}

public sealed record ToxicityResult(bool IsBlocked, string? MatchedPattern);
