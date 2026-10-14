using System.Globalization;
using System.Text;

namespace PharmaChat.Agents.Core.Skills;

/// <summary>
/// Strips Vietnamese (and general Latin) diacritics from text so regex/keyword
/// matching works whether the user types "dau nguc" or "đau ngực".
/// Uses Unicode normalization form D to decompose characters, then removes
/// combining marks (Unicode category Mn).
/// </summary>
public static class VietnameseNormalizer
{
    /// <summary>
    /// Removes diacritics and normalizes whitespace.  The result is lowercased,
    /// trimmed, and collapses multiple spaces into one.
    /// </summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Decompose characters (e.g. 'ế' → 'e' + circumflex + acute).
        // Note: 'đ'/'Đ' (D with stroke) does NOT decompose under NFD — map manually.
        var decomposed = text
            .Replace('đ', 'd')
            .Replace('Đ', 'D')
            .Normalize(NormalizationForm.FormD);

        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            // Unicode category "Mark, Nonspacing" = diacritics / combining marks
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        // Recompose, lowercase, trim, collapse multiple spaces
        var raw = sb.ToString()
            .Normalize(NormalizationForm.FormC)
            .ToLowerInvariant()
            .Trim();
        return string.Join(" ", raw.Split(Array.Empty<char>(), StringSplitOptions.RemoveEmptyEntries));
    }
}
