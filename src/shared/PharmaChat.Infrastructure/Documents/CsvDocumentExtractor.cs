using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace PharmaChat.Infrastructure.Documents;

internal static class CsvDocumentExtractor
{
    // TextFieldParser repeatedly copies long logical records; bound them before parsing.
    private const int MaxRecordChars = 262_144;
    public static string Extract(string content, CancellationToken ct)
    {
        List<string[]>? selected = null;
        List<string[]>? singleColumn = null;
        var separatedInput = false;
        var limited = false;
        foreach (var delimiter in new[] { ",", ";", "\t" })
        {
            ct.ThrowIfCancellationRequested();
            var syntaxValid = ValidQuotes(content, delimiter[0], ct, out var separated, out var overBudget);
            separatedInput |= separated;
            limited |= overBudget;
            if (!syntaxValid) continue;
            using var reader = new StringReader(content);
            using var parser = new TextFieldParser(reader)
            {
                TextFieldType = FieldType.Delimited,
                HasFieldsEnclosedInQuotes = true,
                TrimWhiteSpace = false
            };
            parser.SetDelimiters(delimiter);
            var rows = new List<string[]>();
            var cells = 0;
            var valid = true;
            try
            {
                while (!parser.EndOfData)
                {
                    ct.ThrowIfCancellationRequested();
                    var row = parser.ReadFields()!;
                    if (rows.Count > 0 && row.Length != rows[0].Length) { valid = false; break; }
                    cells += row.Length;
                    if (cells > DocumentTextExtractor.MaxCells)
                        throw new DocumentValidationException("document_resource_limit");
                    rows.Add(row);
                }
            }
            catch (MalformedLineException) { valid = false; }
            if (!valid || rows.Count == 0) continue;
            if (rows[0].Length == 1) singleColumn ??= rows;
            else if (selected is null) selected = rows;
            else throw new DocumentValidationException("document_csv_ambiguous");
        }
        if (selected is null && !separatedInput) selected = singleColumn;
        if (selected is null) throw new DocumentValidationException(limited ? "document_resource_limit" : "document_csv_invalid");
        if (!selected.Any(row => row.Any(cell => !string.IsNullOrWhiteSpace(cell))))
            throw new DocumentValidationException("document_empty");
        var result = new StringBuilder();
        var outputBytes = 0;
        void Append(string value)
        {
            outputBytes += Encoding.UTF8.GetByteCount(value);
            if (outputBytes > DocumentTextExtractor.MaxOfficeMarkdownBytes)
                throw new DocumentValidationException("document_resource_limit");
            result.Append(value);
        }
        for (var r = 0; r < selected.Count; r++)
        {
            ct.ThrowIfCancellationRequested();
            Append("|");
            foreach (var cell in selected[r])
                Append(" " + cell.Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "<br>") + " |");
            Append("\n");
            if (r != 0) continue;
            Append("|");
            foreach (var _ in selected[r]) Append(" --- |");
            Append("\n");
        }
        return result.ToString();
    }

    // TextFieldParser tolerates quotes inside bare fields; reject those before parsing.
    private static bool ValidQuotes(string content, char delimiter, CancellationToken ct, out bool separated, out bool overBudget)
    {
        separated = false;
        overBudget = false;
        var quoted = false;
        var fieldStart = true;
        var closed = false;
        var cells = 0;
        var columns = 1;
        var rowHasContent = false;
        var recordStart = 0;
        for (var i = 0; i < content.Length; i++)
        {
            if (i % 8192 == 0) ct.ThrowIfCancellationRequested();
            var c = content[i];
            if (i - recordStart + 1 > MaxRecordChars && (quoted || c is not '\r' and not '\n'))
            {
                overBudget = true;
                return false;
            }
            if (quoted)
            {
                if (c != '"') continue;
                if (i + 1 < content.Length && content[i + 1] == '"') { i++; continue; }
                quoted = false;
                closed = true;
            }
            else if (c == delimiter)
            {
                separated = true;
                columns++;
                rowHasContent = true;
                fieldStart = true;
                closed = false;
            }
            else if (c is '\r' or '\n')
            {
                if (rowHasContent) cells += columns;
                columns = 1;
                rowHasContent = false;
                fieldStart = true;
                closed = false;
                if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                recordStart = i + 1;
            }
            else if (closed) return false;
            else if (c == '"')
            {
                if (!fieldStart) return false;
                quoted = true;
                rowHasContent = true;
                fieldStart = false;
            }
            else { fieldStart = false; rowHasContent |= !char.IsWhiteSpace(c); }
            if (i - recordStart + 1 > MaxRecordChars ||
                cells + (rowHasContent ? columns : 0) > DocumentTextExtractor.MaxCells)
            {
                overBudget = true;
                return false;
            }
        }
        return !quoted;
    }
}
