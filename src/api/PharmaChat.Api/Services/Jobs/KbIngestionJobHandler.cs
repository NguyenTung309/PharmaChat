using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Jobs;
using PharmaChat.Infrastructure.Documents;

namespace PharmaChat.Api.Services.Jobs;

public sealed record KbIngestionPayload(Guid DocumentId, Guid VersionId);

public sealed class KbIngestionJobHandler(AppDbContext db, DocumentStorage storage, TimeProvider clock) : IJobHandler
{
    internal static readonly HashSet<string> ErrorCodes = ["document_invalid_metadata", "document_invalid_name",
        "document_unsupported_type", "document_invalid_mime", "document_too_large", "document_empty",
        "document_invalid_encoding", "document_binary", "document_missing", "document_corrupt", "document_invalid_storage", "document_storage_unavailable",
        "document_protected", "document_invalid_package", "document_resource_limit", "document_formula_uncached",
        "document_csv_invalid", "document_csv_ambiguous", "document_pdf_invalid", "document_pdf_no_text"];

    public string Kind => "kb_ingestion";

    public async Task HandleAsync(BackgroundJob job, JobExecutionContext context, CancellationToken ct)
    {
        KbIngestionPayload payload;
        try { payload = JsonSerializer.Deserialize<KbIngestionPayload>(job.PayloadJson) ?? throw new JsonException(); }
        catch (JsonException) { throw new JobFailureException("document_invalid_metadata", false); }
        var source = await (from originalDocument in db.KbDocuments.IgnoreQueryFilters().AsNoTracking()
            join version in db.KbVersions.IgnoreQueryFilters().AsNoTracking() on originalDocument.VersionId equals version.Id
            join module in db.KbModules.IgnoreQueryFilters().AsNoTracking() on version.KbModuleId equals module.Id
            where originalDocument.Id == payload.DocumentId && version.Id == payload.VersionId && originalDocument.JobId == job.Id
                && originalDocument.TenantId == job.TenantId && originalDocument.ModuleId == module.Id && module.TenantId == job.TenantId
                && version.IngestionJobId == job.Id && module.DeletedAt == null && version.DeletedAt == null
            select new { Document = originalDocument, version.IngestionStatus, version.IngestionErrorCode }).SingleOrDefaultAsync(ct);
        if (source is null || job.Kind != Kind) throw new JobFailureException("document_invalid_metadata", false);
        // The ready marker survives worker crashes and protects later draft edits from a replay.
        if (source.IngestionStatus == "ready") return;
        if (source.IngestionStatus != "pending")
            throw new JobFailureException(ErrorCodes.Contains(source.IngestionErrorCode ?? "") ? source.IngestionErrorCode! : "document_invalid_metadata", false);
        var document = source.Document;
        try
        {
            await context.ReportProgressAsync("validating", 0, 1, ct);
            DocumentTextExtractor.ValidateFile(document.OriginalName, document.ContentType);
            if (document.SizeBytes <= 0 || document.SizeBytes > DocumentStorage.MaxFileBytes
                || !Guid.TryParseExact(document.StorageKey, "N", out _) || document.Sha256.Length != 64
                || !document.Sha256.All(char.IsAsciiHexDigit)
                || !string.Equals(Path.GetExtension(document.OriginalName), document.Extension, StringComparison.OrdinalIgnoreCase))
                throw new DocumentValidationException("document_corrupt");
            using var bytes = new MemoryStream();
            await using (var original = storage.OpenRead(job.TenantId, document.StorageKey))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await original.ReadAsync(buffer, ct)) != 0)
                {
                    if (bytes.Length + read > document.SizeBytes) throw new DocumentValidationException("document_corrupt");
                    await bytes.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }
            if (bytes.Length != document.SizeBytes || !Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length)))
                    .Equals(document.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new DocumentValidationException("document_corrupt");
            await context.ReportProgressAsync("extracting", 0, 1, ct);
            bytes.Position = 0;
            var content = await DocumentTextExtractor.ExtractAsync(bytes, document.OriginalName, ct);
            await context.ReportProgressAsync("saving", 0, 1, ct);
            await WriteResultAsync(job, payload, content, null, ct);
            await context.ReportProgressAsync("completed", 1, 1, ct);
        }
        catch (DocumentValidationException error)
        {
            var code = ErrorCodes.Contains(error.Code) ? error.Code : "document_corrupt";
            await WriteResultAsync(job, payload, null, code, ct);
            throw new JobFailureException(code, false);
        }
        catch (FileNotFoundException)
        {
            await WriteResultAsync(job, payload, null, "document_missing", ct);
            throw new JobFailureException("document_missing", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new JobFailureException("document_storage_unavailable", true);
        }
    }

    private async Task WriteResultAsync(BackgroundJob job, KbIngestionPayload payload, string? content,
        string? error, CancellationToken ct)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using var command = new SqlCommand("""
            IF NOT EXISTS(SELECT 1 FROM background_jobs WITH (UPDLOCK,HOLDLOCK)
                WHERE id=@job AND tenant_id=@tenant AND kind='kb_ingestion' AND status='running' AND fence=@fence AND lease_until>@now)
                THROW 51020,'Job lease lost.',1;
            UPDATE v SET content_md=CASE WHEN @error IS NULL THEN @content ELSE v.content_md END,
                ingestion_status=CASE WHEN @error IS NULL THEN 'ready' ELSE 'failed' END,
                ingestion_error_code=@error,updated_at=@now
            FROM kb_versions v JOIN kb_modules m ON m.id=v.kb_module_id
                JOIN kb_documents d ON d.version_id=v.id AND d.module_id=m.id
            WHERE v.id=@version AND d.id=@document AND d.job_id=@job AND v.ingestion_job_id=@job
                AND m.tenant_id=@tenant AND d.tenant_id=@tenant AND m.deleted_at IS NULL AND v.deleted_at IS NULL
                AND v.status='draft' AND v.deployed_at IS NULL AND v.ingestion_status='pending';
            SELECT @@ROWCOUNT;
            """, connection, transaction);
        command.Parameters.AddRange([new("@job", job.Id), new("@tenant", job.TenantId), new("@fence", job.Fence),
            new("@now", clock.GetUtcNow()), new("@version", payload.VersionId), new("@document", payload.DocumentId),
            new SqlParameter("@content", SqlDbType.NVarChar, -1) { Value = (object?)content ?? DBNull.Value },
            new SqlParameter("@error", SqlDbType.NVarChar, 64) { Value = (object?)error ?? DBNull.Value }]);
        try
        {
            if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != 1)
                throw new JobFailureException("document_invalid_metadata", false);
            await transaction.CommitAsync(ct);
        }
        catch (SqlException exception) when (exception.Number == 51020) { throw new JobLeaseLostException(); }
    }
}
