using System.Text;
using System.Security.Cryptography;

namespace PharmaChat.Infrastructure.Documents;

public sealed class DocumentValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public static class DocumentTextExtractor
{
    public const long MaxExpandedBytes = 64 * 1024 * 1024;
    public const int MaxZipEntries = 2048;
    public const int MaxCells = 100_000;
    public const int MaxOfficeMarkdownBytes = 16 * 1024 * 1024;
    public const int MaxXmlDepth = 128;
    public const int MaxXmlElements = 1_000_000;

    public static void ValidateFile(string fileName, string? contentType)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName != fileName.Trim() ||
            fileName.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c)))
            throw new DocumentValidationException("document_invalid_name");
        var extension = Path.GetExtension(fileName);
        var specificMime = extension.ToLowerInvariant() switch
        {
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".csv" => "text/csv",
            ".pdf" => "application/pdf",
            _ => null
        };
        if (specificMime is null && !extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".md", StringComparison.OrdinalIgnoreCase))
            throw new DocumentValidationException("document_unsupported_type");
        var mime = contentType?.Split(';', 2)[0].Trim();
        if (!string.IsNullOrEmpty(mime) && !mime.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            !(specificMime is null
                ? new[] { "text/plain", "text/markdown", "text/x-markdown" }.Contains(mime, StringComparer.OrdinalIgnoreCase)
                : specificMime.Equals(mime, StringComparison.OrdinalIgnoreCase)))
            throw new DocumentValidationException("document_invalid_mime");
    }

    public static string ContentChecksum(string content)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    public static async Task<string> ExtractAsync(Stream source, string fileName, CancellationToken ct = default)
    {
        ValidateFile(fileName, null);
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) != 0)
        {
            if (bytes.Length + read > DocumentStorage.MaxFileBytes)
                throw new DocumentValidationException("document_too_large");
            await bytes.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        ct.ThrowIfCancellationRequested();
        if (Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            bytes.Position = 0;
            return await PdfExtractionProcess.ExtractAsync(bytes, ct);
        }
        if (Path.GetExtension(fileName).Equals(".docx", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(fileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            bytes.Position = 0;
            return OfficeDocumentExtractor.Extract(bytes, Path.GetExtension(fileName).ToLowerInvariant(), ct);
        }
        string content;
        try
        {
            content = new UTF8Encoding(false, true).GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
        }
        catch (DecoderFallbackException)
        {
            throw new DocumentValidationException("document_invalid_encoding");
        }
        if (content.StartsWith('\uFEFF')) content = content[1..];
        content = content.Replace("\r\n", "\n");
        if (string.IsNullOrWhiteSpace(content)) throw new DocumentValidationException("document_empty");
        if (content.Any(c => char.IsControl(c) && c is not '\t' and not '\r' and not '\n'))
            throw new DocumentValidationException("document_binary");
        if (Path.GetExtension(fileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            return CsvDocumentExtractor.Extract(content, ct);
        return content;
    }
}
