using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.KnowledgeBase;

namespace PharmaChat.Api.Services;

public sealed class KbVersionWriter(AppDbContext db)
{
    public async Task<KbVersion> CreateAsync(Guid tenantId, Guid moduleId, string content,
        Guid? actor = null, CancellationToken ct = default, Guid? sourceVersionId = null, string? sourceChecksum = null)
    {
        var versionId = Guid.NewGuid();
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            return await AllocateAsync(tenantId, moduleId, content, actor, versionId, ct, sourceVersionId, sourceChecksum);
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            foreach (var entry in db.ChangeTracker.Entries<KbVersion>().Where(e => e.Entity.Id == versionId).ToArray())
                entry.State = EntityState.Detached;
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var committed = await db.KbVersions.AsNoTracking().SingleOrDefaultAsync(v => v.Id == versionId && v.KbModuleId == moduleId, ct);
            if (committed is not null)
            {
                await transaction.CommitAsync(ct);
                return committed;
            }
            var version = await AllocateAsync(tenantId, moduleId, content, actor, versionId, ct, sourceVersionId, sourceChecksum);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return version;
        });
    }

    private async Task<KbVersion> AllocateAsync(Guid tenantId, Guid moduleId, string content, Guid? actor, Guid versionId, CancellationToken ct,
        Guid? sourceVersionId, string? sourceChecksum)
    {
        var module = db.Database.IsSqlServer()
            ? await db.KbModules.FromSqlInterpolated($"SELECT * FROM kb_modules WITH (UPDLOCK,HOLDLOCK) WHERE id={moduleId}").AsNoTracking()
                .SingleOrDefaultAsync(m => m.TenantId == tenantId && m.Status == "active", ct)
            : await db.KbModules.AsNoTracking().SingleOrDefaultAsync(m => m.Id == moduleId && m.TenantId == tenantId && m.Status == "active", ct);
        if (module is null) throw new KeyNotFoundException("Module not found.");
        var number = (await db.KbVersions.Where(v => v.KbModuleId == moduleId).MaxAsync(v => (int?)v.Version, ct) ?? 0) + 1;
        var version = KbVersion.Create(moduleId, number, content, actor, versionId, sourceVersionId, sourceChecksum, module.ActiveVersionId);
        db.KbVersions.Add(version);
        if (!db.Database.IsRelational()) await db.SaveChangesAsync(ct);
        return version;
    }
}
