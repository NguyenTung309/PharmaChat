namespace PharmaChat.Agents.Core.Skills;

public sealed class IntentClassifier
{
    // Keywords are stored already normalized (no diacritics, lowercase)
    private static readonly Dictionary<string, string[]> IntentKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["product_inquiry"] = new[] { "san pham", "cong dung", "tac dung", "tot cho", "co ban", "giai phap", "thuoc", "boganic", "glucosamine", "bo gan", "men gan" },
        ["price_inquiry"] = new[] { "gia", "bao nhieu", "gia ca", "khuyen mai", "giam gia", "mua o dau", "dat mua" },
        ["symptom"] = new[] { "dau", "met moi", "buon non", "dau bung", "dau dau", "sot", "ho", "ngua", "kho tho", "huyet ap", "men gan cao" },
        ["general"] = new[] { "xin chao", "hello", "cam on", "tam biet" }
    };

    public string Classify(string text)
    {
        var normalizedText = VietnameseNormalizer.Normalize(text);

        foreach (var intent in IntentKeywords)
        {
            foreach (var keyword in intent.Value)
            {
                if (normalizedText.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    return intent.Key;
                }
            }
        }

        return "general";
    }
}
