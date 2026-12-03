using System.Globalization;
using PharmaChat.Api.Endpoints;

namespace PharmaChat.Api.Services.Sales;

public sealed record FeeFact(string PolicyCode, string AppliesTo, long FeeVnd, long DiscountVnd)
{
    public string Canonical => $"{PolicyCode}|{AppliesTo}|{FeeVnd.ToString(CultureInfo.InvariantCulture)}|{DiscountVnd.ToString(CultureInfo.InvariantCulture)}";
}
public sealed record FeePolicy(FeeFact Policy, CartSourceResponse Source);

public static class FeePolicyValidator
{
    private static readonly string[] Headers = ["policy_code", "applies_to", "fee_vnd", "discount_vnd"];
    public static IEnumerable<FeeFact> Rows(string body) => LocatedRows(body).Select(r => r.Fact);
    internal static IEnumerable<(FeeFact Fact, string Raw, int Start, int Length)> LocatedRows(string body)
    {
        int[]? columns = null; var offset = 0;
        foreach (var line in body.Split('\n'))
        {
            var start = offset; var length = line.Count(c => !char.IsWhiteSpace(c)); offset += length;
            if (!line.Contains('|')) { columns = null; continue; }
            var cells = ProductFactValidator.Cells(line);
            if (cells.Any(c => c.Equals("policy_code", StringComparison.OrdinalIgnoreCase)))
            {
                if (cells.Length != 4 || cells.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4 || Headers.Any(h => !cells.Contains(h, StringComparer.OrdinalIgnoreCase)))
                    throw new ArgumentException("invalid_fee_policy");
                columns = Headers.Select(h => Array.FindIndex(cells, c => c.Equals(h, StringComparison.OrdinalIgnoreCase))).ToArray(); continue;
            }
            if (columns is null) continue;
            if (cells.Length == 4 && cells.All(c => c.Trim(':').Length >= 3 && c.Trim(':').All(ch => ch == '-'))) continue;
            if (cells.Length != 4) throw new ArgumentException("invalid_fee_policy");
            var values = columns.Select(i => cells[i]).ToArray();
            if (values[0].Length is < 1 or > 64 || values[0].Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || values[1] != "all" ||
                !long.TryParse(values[2], NumberStyles.None, CultureInfo.InvariantCulture, out var fee) ||
                !long.TryParse(values[3], NumberStyles.None, CultureInfo.InvariantCulture, out var discount)) throw new ArgumentException("invalid_fee_policy");
            yield return (new(values[0], values[1], fee, discount), line.TrimEnd('\r'), start, length);
        }
    }
}
