using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;

namespace PharmaChat.Infrastructure.Documents;

internal static class PdfDocumentExtractor
{
    private const int MaxPages = 200;
    private const int MaxMarkdownBytes = 16 * 1024 * 1024;

    public static string Extract(MemoryStream source, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var filters = new BoundedFilterProvider(ct);
        try
        {
            using var document = PdfDocument.Open(source, new ParsingOptions
            {
                UseLenientParsing = false,
                SkipMissingFonts = false,
                MaxStackDepth = 64,
                UseActualText = true,
                FilterProvider = filters
            });
            filters.ThrowIfFailed();
            if (document.IsEncrypted || document.Structure.Trailer.EncryptionToken is not null)
                throw new DocumentValidationException("document_protected");
            if (document.NumberOfPages > MaxPages)
                throw new DocumentValidationException("document_resource_limit");
            // PdfPig's lookup wrapper casts filter arrays before calling our provider, and font handlers swallow that error.
            foreach (var reference in document.Structure.CrossReferenceTable.ObjectOffsets.Keys)
            {
                ct.ThrowIfCancellationRequested();
                if (document.Structure.TokenScanner.Get(reference)?.Data is not StreamToken stream) continue;
                if (!stream.StreamDictionary.TryGet(NameToken.Filter, out var filter) &&
                    !stream.StreamDictionary.TryGet(NameToken.F, out filter)) continue;
                for (var depth = 0; filter is IndirectReferenceToken indirect; depth++)
                {
                    if (depth == 64) throw filters.Fail();
                    filter = document.Structure.TokenScanner.Get(indirect.Data)?.Data
                        ?? throw filters.Fail("document_pdf_invalid");
                }
                if (filter is not NameToken && (filter is not ArrayToken array || array.Data.Any(item => item is not NameToken)))
                    throw filters.Fail("document_pdf_invalid");
            }
            var markdown = new StringBuilder();
            var byteCount = 0;
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                ct.ThrowIfCancellationRequested();
                var page = document.GetPage(number);
                filters.ThrowIfFailed();
                var text = ContentOrderTextExtractor.GetText(page).Replace("\r\n", "\n").Replace('\r', '\n')
                    .Normalize(NormalizationForm.FormC).Trim();
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (page.NumberOfImages > 0 || page.Paths.Count > 0 || page.Letters.Count > 0)
                        throw new DocumentValidationException("document_pdf_no_text");
                    continue;
                }
                if (text.Any(c => char.IsControl(c) && c is not '\t' and not '\n'))
                    throw new DocumentValidationException("document_pdf_invalid");
                var heading = (markdown.Length == 0 ? "" : "\n") + $"## Trang {number}\n\n";
                var addedBytes = (long)Encoding.UTF8.GetByteCount(heading) + Encoding.UTF8.GetByteCount(text) + 1;
                if (addedBytes > MaxMarkdownBytes - byteCount)
                    throw new DocumentValidationException("document_resource_limit");
                markdown.Append(heading).Append(text).Append('\n');
                byteCount += (int)addedBytes;
            }
            ct.ThrowIfCancellationRequested();
            if (markdown.Length == 0) throw new DocumentValidationException("document_pdf_no_text");
            return markdown.ToString();
        }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException)
        {
            throw new DocumentValidationException("document_protected");
        }
        catch (Exception ex) when (ex is not DocumentValidationException and not OperationCanceledException and not OutOfMemoryException)
        {
            filters.ThrowIfFailed();
            throw new DocumentValidationException("document_pdf_invalid");
        }
    }

    // The stock Flate/LZW decoders allocate their complete output before returning it.
    private sealed class BoundedFilterProvider(CancellationToken ct) : IFilterProvider
    {
        private long remaining = DocumentTextExtractor.MaxExpandedBytes;
        private string? failure;

        public DocumentValidationException Fail(string code = "document_resource_limit")
        {
            failure ??= code;
            return new DocumentValidationException(code);
        }

        public void ThrowIfFailed()
        {
            if (failure is not null) throw new DocumentValidationException(failure);
        }

        public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary)
        {
            try
            {
                if (!dictionary.TryGet(NameToken.Filter, out var token) && !dictionary.TryGet(NameToken.F, out token))
                    return [];
                return token switch
                {
                    NameToken name => GetNamedFilters([name]),
                    ArrayToken array => GetNamedFilters(array.Data.Cast<NameToken>().ToArray()),
                    _ => throw Fail("document_pdf_invalid")
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                throw Fail(ex is DocumentValidationException validation ? validation.Code : "document_pdf_invalid");
            }
        }

        public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names)
        {
            ct.ThrowIfCancellationRequested();
            if (names.Count > 16) throw Fail();
            return names.Select(name => (IFilter)new BoundedFilter(this, name.Data, ct)).ToArray();
        }

        public IReadOnlyList<IFilter> GetAllFilters() => [];

        public void Reserve(long bytes)
        {
            ct.ThrowIfCancellationRequested();
            if (bytes < 0 || bytes > remaining) throw Fail();
            remaining -= bytes;
        }

        public void Check(long bytes)
        {
            ct.ThrowIfCancellationRequested();
            if (bytes < 0 || bytes > remaining) throw Fail();
        }
    }

    private sealed class BoundedFilter(BoundedFilterProvider budget, string name, CancellationToken ct) : IFilter
    {
        public bool IsSupported => true;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken dictionary, IFilterProvider provider, int index)
        {
            try
            {
                return DecodeCore(input, dictionary, provider, index);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                throw budget.Fail(ex is DocumentValidationException validation ? validation.Code : "document_pdf_invalid");
            }
        }

        private Memory<byte> DecodeCore(Memory<byte> input, DictionaryToken dictionary, IFilterProvider provider, int index)
        {
            ct.ThrowIfCancellationRequested();
            if (name is "FlateDecode" or "Fl")
            {
                var parameters = DecodeParameterResolver.GetFilterParameters(dictionary, index);
                var predictor = Parameter(parameters, NameToken.Predictor, 1);
                var columns = Parameter(parameters, NameToken.Columns, 1);
                var colors = Parameter(parameters, NameToken.Colors, 1);
                var bits = Parameter(parameters, NameToken.BitsPerComponent, 8);
                var rowBytes = (long)columns * colors * bits;
                if (predictor != 1 && (predictor is not 2 and not (>= 10 and <= 15) ||
                    columns <= 0 || colors is < 1 or > 32 || bits is not 1 and not 2 and not 4 and not 8 and not 16 ||
                    rowBytes <= 0 || rowBytes > 65536L * 8 || predictor == 2 && bits != 8))
                    throw budget.Fail();
                using var encoded = MemoryMarshal.TryGetArray((ReadOnlyMemory<byte>)input, out var segment)
                    ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, false)
                    : new MemoryStream(input.ToArray(), false);
                using var deflate = new ZLibStream(encoded, CompressionMode.Decompress);
                using var output = new MemoryStream();
                var buffer = new byte[8192];
                int count;
                try
                {
                    while ((count = deflate.Read(buffer)) != 0)
                    {
                        budget.Reserve(count);
                        if (output.Length + count > output.Capacity)
                            output.Capacity = (int)Math.Min(DocumentTextExtractor.MaxExpandedBytes,
                                Math.Max(output.Length + count, Math.Max(8192L, output.Capacity * 2L)));
                        output.Write(buffer, 0, count);
                    }
                }
                catch (InvalidDataException)
                {
                    throw budget.Fail("document_pdf_invalid");
                }
                var decoded = output.GetBuffer().AsMemory(0, (int)output.Length);
                return predictor == 1 ? decoded : DecodePredictor(decoded, predictor, (int)((rowBytes + 7) / 8),
                    (colors * bits + 7) / 8);
            }
            IFilter decoder;
            switch (name)
            {
                case "ASCII85Decode" or "A85":
                    budget.Check(input.Length * 4L);
                    decoder = new Ascii85Filter();
                    break;
                case "ASCIIHexDecode" or "AHx":
                    budget.Check(input.Length);
                    decoder = new AsciiHexDecodeFilter();
                    break;
                default:
                    // shortcut: other codecs and packed TIFF predictors wait for a bounded decoder.
                    throw budget.Fail();
            }
            var result = decoder.Decode(input, dictionary, provider, index);
            budget.Reserve(result.Length);
            return result;
        }

        private int Parameter(DictionaryToken parameters, NameToken key, int fallback)
        {
            if (!parameters.TryGet(key, out var token)) return fallback;
            if (token is not NumericToken numeric || numeric.Data != numeric.Int) throw budget.Fail();
            return numeric.Int;
        }

        private Memory<byte> DecodePredictor(Memory<byte> bytes, int predictor, int rowBytes, int pixelBytes)
        {
            var data = bytes.Span;
            var encodedRowBytes = rowBytes + (predictor >= 10 ? 1 : 0);
            if (data.Length % encodedRowBytes != 0) throw budget.Fail("document_pdf_invalid");
            var rows = data.Length / encodedRowBytes;
            var output = new byte[rows * rowBytes];
            for (var row = 0; row < rows; row++)
            {
                ct.ThrowIfCancellationRequested();
                var filter = predictor == 2 ? 1 : data[row * encodedRowBytes];
                if (filter > 4) throw budget.Fail("document_pdf_invalid");
                for (var column = 0; column < rowBytes; column++)
                {
                    var position = row * rowBytes + column;
                    var value = data[row * encodedRowBytes + column + (predictor >= 10 ? 1 : 0)];
                    var left = column < pixelBytes ? 0 : output[position - pixelBytes];
                    var above = row == 0 ? 0 : output[position - rowBytes];
                    var upperLeft = row == 0 || column < pixelBytes ? 0 : output[position - rowBytes - pixelBytes];
                    var add = filter switch
                    {
                        0 => 0,
                        1 => left,
                        2 => above,
                        3 => (left + above) / 2,
                        _ => Paeth(left, above, upperLeft)
                    };
                    output[position] = unchecked((byte)(value + add));
                }
            }
            return output;
        }

        private static int Paeth(int left, int above, int upperLeft)
        {
            var estimate = left + above - upperLeft;
            var leftDistance = Math.Abs(estimate - left);
            var aboveDistance = Math.Abs(estimate - above);
            var diagonalDistance = Math.Abs(estimate - upperLeft);
            return leftDistance <= aboveDistance && leftDistance <= diagonalDistance ? left
                : aboveDistance <= diagonalDistance ? above : upperLeft;
        }
    }
}
