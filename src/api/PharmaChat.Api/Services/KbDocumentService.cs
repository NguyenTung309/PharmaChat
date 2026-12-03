using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Infrastructure.Documents;

namespace PharmaChat.Api.Services;

public sealed record DocumentAccepted(Guid DocumentId, Guid VersionId, Guid JobId);
public sealed record DocumentMetadata(Guid Id, Guid ModuleId, Guid VersionId, int Version, string OriginalName,
    string ContentType, string Extension, long SizeBytes, string Sha256, DateTimeOffset CreatedAt,
    Guid? CreatedBy, Guid JobId, string Status, string? ErrorCode);

public sealed class KbDocumentService(AppDbContext db, ITenantAccessor tenant, DocumentStorage storage,
    KbVersionWriter versions, SqlJobStore jobs, JobWakeSignal wake)
{
    public Task<bool> OwnsModuleAsync(Guid moduleId, CancellationToken ct) =>
        db.KbModules.AnyAsync(m => m.Id == moduleId && m.TenantId == tenant.TenantId && m.Status == "active" && m.DeletedAt == null, ct);

    public async Task<DocumentAccepted> UploadAsync(Guid moduleId, Guid requestId, IFormFile file, Guid? actor,
        CancellationToken ct)
    {
        if (!await OwnsModuleAsync(moduleId, ct)) throw new KeyNotFoundException();
        if (requestId == Guid.Empty) throw new DocumentValidationException("document_conflict");
        DocumentTextExtractor.ValidateFile(file.FileName, file.ContentType);
        if (file.Length > DocumentStorage.MaxFileBytes) throw new DocumentValidationException("document_too_large");
        if (file.Length == 0) throw new DocumentValidationException("document_empty");
        var mime = file.ContentType.Split(';')[0].Trim().ToLowerInvariant();
        await using var source = file.OpenReadStream();
        var stored = await storage.SaveAsync(tenant.TenantId, source, ct);
        var retained = false;
        try
        {
            var accepted = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                // A retry re-reads durable request identity after an uncertain commit.
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var lockName = $"kb-document:{tenant.TenantId:N}:{requestId:N}";
                await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r INT; EXEC @r=sp_getapplock @Resource={lockName}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; IF @r<0 THROW 51000,'Document lock unavailable',1;", ct);
                var existing = await db.KbDocuments.SingleOrDefaultAsync(d => d.RequestId == requestId && d.TenantId == tenant.TenantId, ct);
                if (existing is not null)
                {
                    if (existing.ModuleId != moduleId || existing.OriginalName != file.FileName || existing.ContentType != mime ||
                        existing.Sha256 != stored.Sha256 || existing.SizeBytes != stored.SizeBytes)
                        throw new DocumentValidationException("document_conflict");
                    await transaction.CommitAsync(ct);
                    retained = existing.StorageKey == stored.StorageKey;
                    return new DocumentAccepted(existing.Id, existing.VersionId, existing.JobId);
                }
                var version = await versions.CreateAsync(tenant.TenantId, moduleId, "", actor, ct);
                var documentId = Guid.NewGuid();
                var job = jobs.Enqueue(tenant.TenantId, "kb_ingestion", requestId.ToString("N"),
                    JsonSerializer.Serialize(new KbIngestionPayload(documentId, version.Id)));
                version.BeginIngestion(job.Id);
                db.KbDocuments.Add(new KbDocument
                {
                    Id = documentId, TenantId = tenant.TenantId, ModuleId = moduleId, VersionId = version.Id,
                    JobId = job.Id, RequestId = requestId, StorageKey = stored.StorageKey,
                    OriginalName = file.FileName, ContentType = mime, Extension = Path.GetExtension(file.FileName).ToLowerInvariant(),
                    SizeBytes = stored.SizeBytes, Sha256 = stored.Sha256, CreatedBy = actor, CreatedAt = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                retained = true;
                return new DocumentAccepted(documentId, version.Id, job.Id);
            });
            wake.Pulse();
            return accepted;
        }
        finally
        {
            if (!retained)
            {
                // Never remove an original after an uncertain SQL commit; keep it if SQL cannot prove it is unreferenced.
                try
                {
                    if (!await db.KbDocuments.AnyAsync(d => d.StorageKey == stored.StorageKey && d.TenantId == tenant.TenantId, CancellationToken.None))
                        storage.Delete(tenant.TenantId, stored.StorageKey);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
            }
        }
    }

    public async Task<List<DocumentMetadata>?> ListAsync(Guid moduleId, CancellationToken ct)
    {
        if (!await db.KbModules.AnyAsync(m => m.Id == moduleId && m.TenantId == tenant.TenantId
            && (m.Status == "archived" || m.Status == "active" && m.DeletedAt == null), ct)) return null;
        return await (from d in db.KbDocuments.AsNoTracking()
                      join v in db.KbVersions on d.VersionId equals v.Id
                      join j in db.BackgroundJobs on d.JobId equals j.Id
                      where d.ModuleId == moduleId && d.TenantId == tenant.TenantId && v.KbModuleId == moduleId
                          && v.IngestionJobId == d.JobId && j.TenantId == tenant.TenantId
                      orderby d.CreatedAt descending
                      select new DocumentMetadata(d.Id, d.ModuleId, d.VersionId, v.Version, d.OriginalName,
                          d.ContentType, d.Extension, d.SizeBytes, d.Sha256, d.CreatedAt, d.CreatedBy, d.JobId,
                          v.IngestionStatus == "pending" && j.Status == "failed" ? "failed" : v.IngestionStatus ?? "pending",
                          v.IngestionErrorCode ?? j.ErrorCode)).ToListAsync(ct);
    }

    public Task<KbDocument?> FindAsync(Guid moduleId, Guid documentId, CancellationToken ct) =>
        (from d in db.KbDocuments.AsNoTracking()
         join m in db.KbModules on d.ModuleId equals m.Id
         join v in db.KbVersions on d.VersionId equals v.Id
         join j in db.BackgroundJobs on d.JobId equals j.Id
         where d.Id == documentId && d.ModuleId == moduleId && d.TenantId == tenant.TenantId
             && m.TenantId == tenant.TenantId && (m.Status == "archived" || m.Status == "active" && m.DeletedAt == null) && v.KbModuleId == moduleId
             && v.IngestionJobId == d.JobId && j.TenantId == tenant.TenantId
         select d).SingleOrDefaultAsync(ct);

    public FileStream OpenRead(KbDocument document) => storage.OpenRead(tenant.TenantId, document.StorageKey);

    public Task<Guid?> LegacyModuleAsync(Guid versionId, CancellationToken ct) =>
        (from v in db.KbVersions join m in db.KbModules on v.KbModuleId equals m.Id
         where v.Id == versionId && m.TenantId == tenant.TenantId && m.Status == "active"
             && v.Status == "draft" && v.DeployedAt == null && v.IngestionStatus == null
         select (Guid?)m.Id).SingleOrDefaultAsync(ct);
}
