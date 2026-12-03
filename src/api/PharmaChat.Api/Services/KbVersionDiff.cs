using PharmaChat.Api.Endpoints;

namespace PharmaChat.Api.Services;

internal static class KbVersionDiff
{
    public static IReadOnlyList<KbDiffLine> Build(string from, string to)
    {
        var fromCount = CountLines(from);
        var toCount = ReferenceEquals(from, to) ? fromCount : CountLines(to);
        // shortcut: dense documents use whole-source blocks, add bounded finer grouping if large-document navigation needs it.
        if ((long)fromCount + toCount > 20_000)
        {
            if (string.Equals(from, to, StringComparison.Ordinal))
                return [new("unchanged", from, 1, 1, fromCount)];
            var blocks = new List<KbDiffLine>(2);
            if (fromCount > 0) blocks.Add(new("removed", from, 1, null, fromCount));
            if (toCount > 0) blocks.Add(new("added", to, null, 1, toCount));
            return blocks;
        }
        var before = SplitLines(from);
        var after = SplitLines(to);
        var result = new List<KbDiffLine>();
        var prefix = 0;
        while (prefix < before.Count && prefix < after.Count && before[prefix] == after[prefix])
        {
            result.Add(new("unchanged", before[prefix], prefix + 1, prefix + 1));
            prefix++;
        }
        var endBefore = before.Count;
        var endAfter = after.Count;
        while (endBefore > prefix && endAfter > prefix && before[endBefore - 1] == after[endAfter - 1])
        {
            endBefore--;
            endAfter--;
        }
        var rows = endBefore - prefix;
        var columns = endAfter - prefix;
        var cells = (long)(rows + 1) * (columns + 1);
        var maxLineLength = Math.Max(before.Count == 0 ? 0 : before.Max(l => l.Length), after.Count == 0 ? 0 : after.Max(l => l.Length));
        if (rows > 0 && columns > 0 && cells <= 262_144 && cells * Math.Max(1, maxLineLength) <= 4_194_304)
        {
            var lengths = new int[rows + 1, columns + 1];
            for (var i = rows - 1; i >= 0; i--)
                for (var j = columns - 1; j >= 0; j--)
                    lengths[i, j] = before[prefix + i] == after[prefix + j]
                        ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            var r = 0;
            var c = 0;
            while (r < rows || c < columns)
            {
                if (r < rows && c < columns && before[prefix + r] == after[prefix + c])
                {
                    result.Add(new("unchanged", before[prefix + r], prefix + r + 1, prefix + c + 1));
                    r++; c++;
                }
                else if (r < rows && (c == columns || lengths[r + 1, c] >= lengths[r, c + 1]))
                {
                    result.Add(new("removed", before[prefix + r], prefix + r + 1, null));
                    r++;
                }
                else
                {
                    result.Add(new("added", after[prefix + c], null, prefix + c + 1));
                    c++;
                }
            }
        }
        else
        {
            // shortcut: expensive middles are replaced losslessly, use a bounded linear-space diff if finer large-document matching is needed.
            for (var i = prefix; i < endBefore; i++) result.Add(new("removed", before[i], i + 1, null));
            for (var j = prefix; j < endAfter; j++) result.Add(new("added", after[j], null, j + 1));
        }
        for (var i = endBefore; i < before.Count; i++)
            result.Add(new("unchanged", before[i], i + 1, endAfter++ + 1));
        return result;
    }

    private static int CountLines(string text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\r' or '\n')) continue;
            count++;
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
        }
        if (text.Length > 0 && text[^1] is not ('\r' or '\n')) count++;
        return count;
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\r' or '\n')) continue;
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            lines.Add(text[start..(i + 1)]);
            start = i + 1;
        }
        if (start < text.Length) lines.Add(text[start..]);
        return lines;
    }
}
