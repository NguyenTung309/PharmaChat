using System.Security.Cryptography;

namespace PharmaChat.Infrastructure.Documents;

public sealed record StoredDocument(string StorageKey, long SizeBytes, string Sha256);

public sealed class DocumentStorage
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    private readonly string _root;

    public DocumentStorage(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _root = Path.GetFullPath(rootPath);
        RejectReparse(_root);
    }

    public async Task<StoredDocument> SaveAsync(Guid tenantId, Stream source, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var key = Guid.NewGuid().ToString("N");
        var directory = TenantDirectory(tenantId);
        Directory.CreateDirectory(directory);
        RejectReparse(directory);
        var path = Path.Combine(directory, key);
        var temporaryPath = path + ".tmp";
        try
        {
            long size = 0;
            string checksum;
            await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, FileOptions.Asynchronous))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) != 0)
                {
                    size += read;
                    if (size > MaxFileBytes) throw new DocumentValidationException("document_too_large");
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    hash.AppendData(buffer, 0, read);
                }
                if (size == 0) throw new DocumentValidationException("document_empty");
                checksum = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path);
            return new StoredDocument(key, size, checksum);
        }
        finally
        {
            try
            {
                RejectReparse(temporaryPath);
                File.Delete(temporaryPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (DocumentValidationException) { }
        }
    }

    public FileStream OpenRead(Guid tenantId, string storageKey)
    {
        try
        {
            return new FileStream(DocumentPath(tenantId, storageKey), FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (DirectoryNotFoundException)
        {
            throw new FileNotFoundException("Document not found.");
        }
    }

    public void Delete(Guid tenantId, string storageKey)
    {
        try { File.Delete(DocumentPath(tenantId, storageKey)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (DocumentValidationException) { }
    }

    private string TenantDirectory(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new DocumentValidationException("document_invalid_storage");
        var directory = Path.Combine(_root, tenantId.ToString("N"));
        RejectReparse(directory);
        return directory;
    }

    private string DocumentPath(Guid tenantId, string storageKey)
    {
        if (storageKey is not { Length: 32 } || storageKey.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw new DocumentValidationException("document_invalid_storage");
        var path = Path.Combine(TenantDirectory(tenantId), storageKey);
        RejectReparse(path);
        return path;
    }

    private static void RejectReparse(string path)
    {
        // The configured root must be writable only by the app identity, preventing concurrent local path replacement.
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new DocumentValidationException("document_invalid_storage");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
