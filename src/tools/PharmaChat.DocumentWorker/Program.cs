using System.Text;
using PharmaChat.Infrastructure.Documents;

// A small file protocol keeps parser data and errors out of process logs.
if (args.Length != 2) return 3;
try
{
    if (new FileInfo(args[0]).Length > DocumentStorage.MaxFileBytes) return 3;
    using var input = new MemoryStream(await File.ReadAllBytesAsync(args[0]));
    var text = PdfDocumentExtractor.Extract(input, CancellationToken.None);
    await File.WriteAllTextAsync(args[1], text, new UTF8Encoding(false, true));
    return 0;
}
catch (DocumentValidationException error)
{
    Console.Write(error.Code);
    return 2;
}
catch (OutOfMemoryException) { return 3; }
catch { return 3; }
