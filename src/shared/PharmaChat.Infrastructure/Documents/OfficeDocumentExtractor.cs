using System.Globalization;
using System.IO.Compression;
using System.IO.Packaging;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;
using S = DocumentFormat.OpenXml.Spreadsheet;

namespace PharmaChat.Infrastructure.Documents;

internal static class OfficeDocumentExtractor
{
    private const string SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        var crc = (uint)value;
        for (var bit = 0; bit < 8; bit++) crc = (crc & 1) == 0 ? crc >> 1 : 0xedb88320u ^ (crc >> 1);
        return crc;
    }).ToArray();
    private static DocumentValidationException Invalid() => new("document_invalid_package");
    private static DocumentValidationException Limit() => new("document_resource_limit");

    public static string Extract(MemoryStream source, string extension, CancellationToken ct)
    {
        var magic = source.GetBuffer().AsSpan(0, (int)Math.Min(source.Length, 8));
        if (magic.StartsWith(new byte[] { 0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1 }))
            throw new DocumentValidationException("document_protected");
        if (!magic.StartsWith(new byte[] { 0x50, 0x4b, 0x03, 0x04 })) throw Invalid();
        try
        {
            Preflight(source, extension, ct);
            source.Position = 0;
            var settings = new OpenSettings { AutoSave = false, MaxCharactersInPart = DocumentTextExtractor.MaxExpandedBytes };
            var output = new MarkdownOutput(ct);
            if (extension == ".docx")
            {
                using var document = WordprocessingDocument.Open(source, false, settings);
                var main = document.MainDocumentPart;
                if (main?.ContentType != "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml" || main.Document?.Body is null)
                    throw Invalid();
                foreach (var block in WordBlocks(main.Document.Body, ct)) output.Block(block);
            }
            else
            {
                using var document = SpreadsheetDocument.Open(source, false, settings);
                var main = document.WorkbookPart;
                if (main?.ContentType != "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml" || main.Workbook?.Sheets is null)
                    throw Invalid();
                ExtractWorkbook(main, output, ct);
            }
            return output.Finish();
        }
        catch (DocumentValidationException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or OpenXmlPackageException or XmlException or FormatException or
                                   ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            throw Invalid();
        }
    }

    private static void Preflight(MemoryStream source, string extension, CancellationToken ct)
    {
        source.Position = 0;
        using var zip = new ZipArchive(source, ZipArchiveMode.Read, true);
        if (zip.Entries.Count > DocumentTextExtractor.MaxZipEntries) throw Limit();
        long expanded = 0;
        var cells = 0;
        var rows = 0;
        var elements = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var contentTypes = zip.GetEntry("[Content_Types].xml") ?? throw Invalid();
        var buffer = new byte[81920];
        foreach (var entry in zip.Entries.OrderBy(entry => entry == contentTypes ? 0 : 1))
        {
            ct.ThrowIfCancellationRequested();
            if (entry.IsEncrypted) throw new DocumentValidationException("document_protected");
            if (!names.Add(entry.FullName) || entry.FullName.StartsWith('/') || entry.FullName.Contains('\\') ||
                entry.FullName.Split('/').Any(p => p == "..")) throw Invalid();
            if (entry.Length > DocumentTextExtractor.MaxExpandedBytes - expanded) throw Limit();
            var isCatalog = entry == contentTypes;
            var partName = isCatalog || entry.FullName.EndsWith('/') ? "" : NormalizePartName(entry.FullName);
            var contentType = overrides.GetValueOrDefault(partName) ?? defaults.GetValueOrDefault(Path.GetExtension(entry.FullName).TrimStart('.'));
            var isXml = isCatalog || IsXmlContentType(contentType) || entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                        entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            using var input = entry.Open();
            using var part = new MemoryStream();
            int read;
            long actual = 0;
            var crc = uint.MaxValue;
            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                ct.ThrowIfCancellationRequested();
                actual += read;
                expanded += read;
                if (expanded > DocumentTextExtractor.MaxExpandedBytes) throw Limit();
                for (var i = 0; i < read; i++) crc = CrcTable[(crc ^ buffer[i]) & 0xff] ^ (crc >> 8);
                if (isXml) part.Write(buffer, 0, read);
            }
            if (actual != entry.Length || (crc ^ uint.MaxValue) != entry.Crc32) throw Invalid();
            if (part.Length == 0) continue;
            part.Position = 0;
            using var reader = XmlReader.Create(part, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = DocumentTextExtractor.MaxExpandedBytes, MaxCharactersFromEntities = 1024
            });
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.Depth > DocumentTextExtractor.MaxXmlDepth) throw Limit();
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (++elements > DocumentTextExtractor.MaxXmlElements) throw Limit();
                if (isCatalog)
                {
                    if (reader.Depth == 0 && (reader.LocalName != "Types" || reader.NamespaceURI != ContentTypesNamespace)) throw Invalid();
                    if (reader.NamespaceURI == ContentTypesNamespace && reader.LocalName is "Override" or "Default")
                    {
                        var mime = reader.GetAttribute("ContentType");
                        if (string.IsNullOrWhiteSpace(mime) || mime.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase)) throw Invalid();
                        if (reader.LocalName == "Override")
                        {
                            var name = reader.GetAttribute("PartName");
                            if (name is null || !name.StartsWith('/') || !overrides.TryAdd(NormalizePartName(name), mime)) throw Invalid();
                        }
                        else
                        {
                            var suffix = reader.GetAttribute("Extension");
                            if (string.IsNullOrWhiteSpace(suffix) || !defaults.TryAdd(suffix, mime)) throw Invalid();
                        }
                    }
                }
                if (reader.LocalName == "c" && reader.NamespaceURI == SpreadsheetNamespace && ++cells > DocumentTextExtractor.MaxCells) throw Limit();
                if (reader.LocalName == "row" && reader.NamespaceURI == SpreadsheetNamespace && ++rows > DocumentTextExtractor.MaxCells) throw Limit();
                if (reader.LocalName == "Override" && (reader.GetAttribute("ContentType") ?? "").Contains("macroEnabled", StringComparison.OrdinalIgnoreCase)) throw Invalid();
                if (reader.LocalName == "Relationship" && reader.GetAttribute("TargetMode") == "External" &&
                    (extension == ".xlsx" || !(reader.GetAttribute("Type") ?? "").EndsWith("/hyperlink", StringComparison.Ordinal))) throw Invalid();
            }
        }
    }

    private static string NormalizePartName(string name)
        => PackUriHelper.GetNormalizedPartUri(PackUriHelper.CreatePartUri(new Uri(name.StartsWith('/') ? name : "/" + name, UriKind.Relative))).ToString();

    private static bool IsXmlContentType(string? contentType)
    {
        var mime = contentType?.Split(';', 2)[0].Trim();
        return mime is not null && (mime.EndsWith("+xml", StringComparison.OrdinalIgnoreCase) ||
            mime.Equals("application/xml", StringComparison.OrdinalIgnoreCase) || mime.Equals("text/xml", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> WordBlocks(OpenXmlElement container, CancellationToken ct)
    {
        foreach (var element in container.ChildElements)
        {
            ct.ThrowIfCancellationRequested();
            if (element is W.Paragraph paragraph)
            {
                var text = WordText(paragraph, ct);
                if (string.IsNullOrWhiteSpace(text)) continue;
                var style = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
                var heading = style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) &&
                              int.TryParse(style[7..], out var level) && level is >= 1 and <= 6 ? new string('#', level) + " " : "";
                yield return heading + text;
            }
            else if (element is W.Table table) yield return WordTable(table, ct);
            else if (element is W.SectionProperties or W.TableCellProperties or W.SdtProperties or W.SdtEndCharProperties or W.CustomXmlProperties) { }
            else if (element.LocalName is "sdt" or "sdtContent" or "customXml" or "ins" or "smartTag")
            {
                foreach (var block in WordBlocks(element, ct)) yield return block;
            }
            else if (element.Descendants<OpenXmlLeafTextElement>().Any(value => !string.IsNullOrWhiteSpace(value.Text)) ||
                     element.LocalName is "altChunk" or "subDoc") throw Invalid();
        }
    }

    private static string WordText(W.Paragraph paragraph, CancellationToken ct)
    {
        var text = new StringBuilder();
        foreach (var element in paragraph.Descendants())
        {
            ct.ThrowIfCancellationRequested();
            if (element is W.FieldCode || element.LocalName is "fldSimple" or "altChunk" ||
                element.LocalName is "drawing" or "pict" or "object" or "sym" or "footnoteReference" or "endnoteReference") throw Invalid();
            if (element is OpenXmlLeafTextElement leaf && element is not W.Text && !string.IsNullOrWhiteSpace(leaf.Text)) throw Invalid();
            if (element is W.Text value) text.Append(value.Text);
            else if (element is W.TabChar) text.Append('\t');
            else if (element is W.Break or W.CarriageReturn) text.Append('\n');
            else if (element.LocalName == "noBreakHyphen") text.Append('\u2011');
            else if (element.LocalName == "softHyphen") text.Append('\u00ad');
            if (text.Length > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
        }
        return text.ToString();
    }

    private static string WordTable(W.Table table, CancellationToken ct)
    {
        var rows = new List<List<string>>();
        var width = table.GetFirstChild<W.TableGrid>()?.Elements<W.GridColumn>().Count() ?? 0;
        if (width > DocumentTextExtractor.MaxCells) throw Limit();
        var vertical = new HashSet<int>();
        long logicalCells = 0;
        long storedBytes = 0;
        foreach (var row in WordChildren<W.TableRow>(table, ct))
        {
            ct.ThrowIfCancellationRequested();
            var values = new List<string>();
            var before = PositiveOrZero(row.TableRowProperties?.GetFirstChild<W.GridBefore>()?.Val?.Value ?? 0);
            if (before > DocumentTextExtractor.MaxCells) throw Limit();
            values.AddRange(Enumerable.Repeat("", before));
            var nextVertical = new HashSet<int>();
            foreach (var cell in WordChildren<W.TableCell>(row, ct))
            {
                ct.ThrowIfCancellationRequested();
                var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                if (span < 1) throw Invalid();
                if ((long)values.Count + span > DocumentTextExtractor.MaxCells) throw Limit();
                var text = string.Join("\n", WordBlocks(cell, ct));
                var merge = cell.TableCellProperties?.VerticalMerge;
                if (merge is not null)
                {
                    var continuation = merge.Val is null || merge.Val.Value == W.MergedCellValues.Continue;
                    for (var column = values.Count; column < values.Count + span; column++)
                    {
                        if (continuation && !vertical.Contains(column)) throw Invalid();
                        nextVertical.Add(column);
                    }
                    if (continuation && !string.IsNullOrWhiteSpace(text)) throw Invalid();
                    if (continuation) text = "";
                }
                var escaped = EscapeCell(text);
                storedBytes += Encoding.UTF8.GetByteCount(escaped);
                if (storedBytes > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
                values.Add(escaped);
                values.AddRange(Enumerable.Repeat("", span - 1));
            }
            var after = PositiveOrZero(row.TableRowProperties?.GetFirstChild<W.GridAfter>()?.Val?.Value ?? 0);
            if ((long)values.Count + after > DocumentTextExtractor.MaxCells) throw Limit();
            values.AddRange(Enumerable.Repeat("", after));
            width = Math.Max(width, values.Count);
            logicalCells += values.Count;
            if (logicalCells > DocumentTextExtractor.MaxCells || (long)(rows.Count + 1) * width > DocumentTextExtractor.MaxCells) throw Limit();
            rows.Add(values);
            if (rows.Count > DocumentTextExtractor.MaxCells) throw Limit();
            vertical = nextVertical;
        }
        if (rows.Count == 0 || width == 0 || !rows.Any(row => row.Any(value => !string.IsNullOrWhiteSpace(value)))) return "";
        return RenderTable(rows.Select(row => (IReadOnlyList<string>)row).ToList(), width, ct);
    }

    private static IEnumerable<T> WordChildren<T>(OpenXmlElement container, CancellationToken ct) where T : OpenXmlElement
    {
        foreach (var element in container.ChildElements)
        {
            ct.ThrowIfCancellationRequested();
            if (element is T value) yield return value;
            else if (element.LocalName is "sdt" or "sdtContent" or "customXml" or "ins" or "smartTag")
                foreach (var child in WordChildren<T>(element, ct)) yield return child;
            else if (element.Descendants<OpenXmlLeafTextElement>().Any(value => !string.IsNullOrWhiteSpace(value.Text))) throw Invalid();
        }
    }

    private static int PositiveOrZero(int value) => value >= 0 ? value : throw Invalid();
    private static string EscapeCell(string value) => value.Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "<br>");

    private static void ExtractWorkbook(WorkbookPart workbook, MarkdownOutput output, CancellationToken ct)
    {
        foreach (var name in workbook.Workbook!.DefinedNames?.Elements<S.DefinedName>() ?? [])
        {
            ct.ThrowIfCancellationRequested();
            ValidateFormula(name.Text);
        }
        var shared = workbook.SharedStringTablePart?.SharedStringTable?.Elements<S.SharedStringItem>().ToArray() ?? [];
        var formats = workbook.WorkbookStylesPart?.Stylesheet?.CellFormats?.Elements<S.CellFormat>().ToArray() ?? [];
        var customFormats = workbook.WorkbookStylesPart?.Stylesheet?.NumberingFormats?.Elements<S.NumberingFormat>()
            .ToDictionary(f => f.NumberFormatId?.Value ?? throw Invalid(), f => f.FormatCode?.Value ?? throw Invalid()) ?? [];
        var date1904 = workbook.Workbook!.WorkbookProperties?.Date1904?.Value == true;
        long actual = 0, rendered = 0, storedBytes = 0;
        var sheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sheetIds = new HashSet<uint>();
        foreach (var sheet in workbook.Workbook.Sheets!.Elements<S.Sheet>())
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(sheet.Name?.Value) || !sheetNames.Add(sheet.Name.Value) ||
                sheet.SheetId?.Value is not uint sheetId || !sheetIds.Add(sheetId) || sheet.Id?.Value is not string relation)
                throw Invalid();
            if (workbook.GetPartById(relation) is not WorksheetPart part) throw Invalid();
            var worksheet = part.Worksheet;
            var data = worksheet?.GetFirstChild<S.SheetData>();
            if (data is null) throw Invalid();
            var rows = new List<SortedDictionary<int, string>>();
            var populated = new Dictionary<(int Column, uint Row), string>();
            var rowNumbers = new HashSet<uint>();
            var width = 0;
            uint previousRow = 0;
            foreach (var row in data.Elements<S.Row>())
            {
                ct.ThrowIfCancellationRequested();
                var number = row.RowIndex?.Value ?? previousRow + 1;
                if (number == 0 || number > 1048576 || number <= previousRow || !rowNumbers.Add(number)) throw Invalid();
                previousRow = number;
                var values = new SortedDictionary<int, string>();
                var previousColumn = 0;
                foreach (var cell in row.Elements<S.Cell>())
                {
                    ct.ThrowIfCancellationRequested();
                    if (++actual > DocumentTextExtractor.MaxCells) throw Limit();
                    var (column, cellRow) = ParseReference(cell.CellReference?.Value ?? throw Invalid());
                    if (cellRow != number || column <= previousColumn) throw Invalid();
                    previousColumn = column;
                    if (rendered + (long)(rows.Count + 1) * Math.Max(width, column) > DocumentTextExtractor.MaxCells) throw Limit();
                    var text = CellText(cell, shared, formats, customFormats, date1904, ct);
                    var escaped = EscapeCell(text);
                    storedBytes += Encoding.UTF8.GetByteCount(escaped);
                    if (storedBytes > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
                    values.Add(column, escaped);
                    if (!string.IsNullOrWhiteSpace(text)) populated.Add((column, number), text);
                    width = Math.Max(width, column);
                }
                rows.Add(values);
                if (rendered + (long)rows.Count * width > DocumentTextExtractor.MaxCells) throw Limit();
            }
            var merged = worksheet!.GetFirstChild<S.MergeCells>();
            var mergedPositions = new HashSet<(int Column, uint Row)>();
            long mergeWork = 0;
            if (merged is not null)
                foreach (var merge in merged.Elements<S.MergeCell>())
                {
                    ct.ThrowIfCancellationRequested();
                    var range = (merge.Reference?.Value ?? throw Invalid()).Split(':');
                    if (range.Length != 2) throw Invalid();
                    var start = ParseReference(range[0]);
                    var end = ParseReference(range[1]);
                    if (start.Column > end.Column || start.Row > end.Row) throw Invalid();
                    mergeWork += (long)(end.Column - start.Column + 1) * (end.Row - start.Row + 1);
                    if (mergeWork > DocumentTextExtractor.MaxCells) throw Limit();
                    for (var r = start.Row; r <= end.Row; r++)
                    {
                        ct.ThrowIfCancellationRequested();
                        for (var c = start.Column; c <= end.Column; c++)
                        {
                            if (!mergedPositions.Add((c, r))) throw Invalid();
                            // A non-anchor value in a merged region would be hidden by Excel.
                            if ((c, r) != start && populated.ContainsKey((c, r))) throw Invalid();
                        }
                    }
                }
            rendered += (long)rows.Count * width;
            output.Block("## " + sheet.Name.Value.Replace("\r", " ").Replace("\n", " "), false);
            if (width == 0 || rows.Count == 0) continue;
            var dense = rows.Select(row => (IReadOnlyList<string>)Enumerable.Range(1, width)
                .Select(column => row.GetValueOrDefault(column, "")).ToArray()).ToList();
            var hasText = dense.Any(row => row.Any(value => !string.IsNullOrWhiteSpace(value)));
            output.Block(RenderTable(dense, width, ct), hasText);
        }
    }

    private static (int Column, uint Row) ParseReference(string reference)
    {
        var i = 0;
        var column = 0;
        while (i < reference.Length && reference[i] is >= 'A' and <= 'Z')
        {
            column = checked(column * 26 + reference[i++] - 'A' + 1);
            if (column > 16384) throw Invalid();
        }
        if (i == 0 || i == reference.Length || reference[i] == '0' || !uint.TryParse(reference.AsSpan(i), NumberStyles.None, CultureInfo.InvariantCulture, out var row) || row is 0 or > 1048576)
            throw Invalid();
        return (column, row);
    }

    private static string CellText(S.Cell cell, S.SharedStringItem[] shared, S.CellFormat[] formats,
        Dictionary<uint, string> customFormats, bool date1904, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var type = cell.DataType?.Value;
        var formula = cell.CellFormula;
        if (formula is not null)
        {
            ValidateFormula(formula.Text);
            if (cell.CellValue is null || type != S.CellValues.String && string.IsNullOrEmpty(cell.CellValue.Text))
                throw new DocumentValidationException("document_formula_uncached");
        }
        var value = cell.CellValue?.Text ?? "";
        if (type == S.CellValues.InlineString)
        {
            if (formula is not null || cell.InlineString is null) throw Invalid();
            return RichText(cell.InlineString, ct);
        }
        if (type == S.CellValues.SharedString)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 0 || index >= shared.Length) throw Invalid();
            return RichText(shared[index], ct);
        }
        if (type == S.CellValues.Boolean) return value switch { "0" => "false", "1" => "true", _ => throw Invalid() };
        if (type == S.CellValues.String) return value;
        if (type == S.CellValues.Error) throw Invalid();
        if (type == S.CellValues.Date)
        {
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)) throw Invalid();
            return date.TimeOfDay == TimeSpan.Zero ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) :
                date.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        }
        if (type is not null && type != S.CellValues.Number) throw Invalid();
        if (value == "") return "";
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) throw Invalid();
        if (cell.StyleIndex is { } style)
        {
            if (style.Value >= formats.Length) throw Invalid();
            var numberFormat = formats[style.Value].NumberFormatId?.Value ?? 0;
            if (IsDateFormat(numberFormat, customFormats)) return ExcelDate(number, date1904);
        }
        return value;
    }

    private static void ValidateFormula(string formula)
    {
        var expression = string.Concat(formula.Where(c => !char.IsWhiteSpace(c)));
        if (expression.IndexOfAny(['[', ']', '|']) >= 0 ||
            new[] { "WEBSERVICE(", "RTD(", "STOCKHISTORY(", "IMAGE(", "CUBEVALUE(", "CUBEMEMBER(", "SQL.REQUEST(" }
                .Any(function => expression.Contains(function, StringComparison.OrdinalIgnoreCase))) throw Invalid();
    }

    private static string RichText(OpenXmlElement element, CancellationToken ct)
    {
        var text = new StringBuilder();
        foreach (var value in element.Descendants<S.Text>())
        {
            ct.ThrowIfCancellationRequested();
            if (value.Ancestors<S.PhoneticRun>().Any()) continue;
            text.Append(value.Text);
            if (text.Length > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
        }
        return text.ToString();
    }

    private static bool IsDateFormat(uint id, Dictionary<uint, string> formats)
    {
        if (id is >= 14 and <= 22 or >= 27 and <= 36 or >= 45 and <= 47 or >= 50 and <= 58) return true;
        if (!formats.TryGetValue(id, out var format)) return false;
        var literal = false;
        var bracket = false;
        var date = false;
        for (var i = 0; i < format.Length; i++)
        {
            var c = char.ToLowerInvariant(format[i]);
            if (c == '"') { literal = !literal; continue; }
            if (literal) continue;
            if (c is '\\' or '_' or '*') { i++; continue; }
            if (c == '[') { bracket = true; continue; }
            if (c == ']') { bracket = false; continue; }
            if (!bracket && c is 'y' or 'd' or 'h' or 's' or 'm') date = true;
        }
        return date;
    }

    private static string ExcelDate(double serial, bool date1904)
    {
        if (serial < 0 || serial > 2958465 || !date1904 && Math.Floor(serial) == 60) throw Invalid();
        DateTime date;
        try { date = (date1904 ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 31)).AddDays(serial - (!date1904 && serial >= 60 ? 1 : 0)); }
        catch (ArgumentOutOfRangeException) { throw Invalid(); }
        return date.TimeOfDay == TimeSpan.Zero ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) :
            date.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
    }

    private static string RenderTable(IReadOnlyList<IReadOnlyList<string>> rows, int width, CancellationToken ct)
    {
        var result = new StringBuilder();
        var bytes = 0;
        void Append(string value)
        {
            bytes = checked(bytes + Encoding.UTF8.GetByteCount(value));
            if (bytes > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
            result.Append(value);
        }
        for (var r = 0; r < rows.Count; r++)
        {
            ct.ThrowIfCancellationRequested();
            if (r > 0) Append("\n");
            Append("|");
            for (var c = 0; c < width; c++) Append(" " + (c < rows[r].Count ? rows[r][c] : "") + " |");
            if (r == 0)
            {
                Append("\n|");
                for (var c = 0; c < width; c++) Append(" --- |");
            }
        }
        return result.ToString();
    }

    private sealed class MarkdownOutput(CancellationToken ct)
    {
        private readonly StringBuilder _text = new();
        private int _bytes;
        private bool _hasText;
        public void Block(string text, bool hasText = true)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(text)) return;
            var separator = _text.Length == 0 ? "" : "\n\n";
            var bytes = Encoding.UTF8.GetByteCount(text) + separator.Length;
            if ((long)_bytes + bytes + 1 > DocumentTextExtractor.MaxOfficeMarkdownBytes) throw Limit();
            _text.Append(separator).Append(text);
            _bytes += bytes;
            _hasText |= hasText;
        }
        public string Finish()
        {
            ct.ThrowIfCancellationRequested();
            if (!_hasText) throw new DocumentValidationException("document_empty");
            return _text.Append('\n').ToString();
        }
    }
}



