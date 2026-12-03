using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.KnowledgeBase;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Api.Services;

public sealed class KbService
{
    private readonly IKbModuleRepository _moduleRepo;
    private readonly IRepository<KbVersion> _versionRepo;
    private readonly ITenantAccessor _tenantAccessor;
    private readonly KbPublishService _publish;
    private readonly KbVersionWriter _versions;
    private readonly AppDbContext _db;

    public KbService(IKbModuleRepository moduleRepo, IRepository<KbVersion> versionRepo, ITenantAccessor tenantAccessor, KbPublishService publish, KbVersionWriter versions, AppDbContext db)
    {
        _moduleRepo = moduleRepo;
        _versionRepo = versionRepo;
        _tenantAccessor = tenantAccessor;
        _publish = publish;
        _versions = versions;
        _db = db;
    }

    private Guid TenantId => _tenantAccessor.TenantId;

    /// <summary>
    /// Loads a version and verifies it belongs to the current tenant by checking that
    /// its parent module is visible (the module repo applies the tenant query filter).
    /// KbVersion itself has no TenantId column, so a module-ownership check is the
    /// only reliable way to prove the version is "ours".
    /// </summary>
    private async Task<KbVersion?> GetOwnedVersionAsync(Guid versionId)
    {
        var version = await _versionRepo.GetByIdAsync(versionId);
        if (version is null) return null;
        var module = await _moduleRepo.GetByIdAsync(version.KbModuleId);
        return module is null ? null : version;
    }

    public async Task<IReadOnlyList<ModuleResponse>> GetModulesAsync()
    {
        return await _db.KbModules.AsNoTracking().Where(m => m.Status == "active" && m.DeletedAt == null)
            .OrderBy(m => m.Name).ThenBy(m => m.Id)
            .Select(m => new ModuleResponse(m.Id, m.Code, m.Name, m.Description, m.Status,
                _db.KbVersions.Count(v => v.KbModuleId == m.Id), m.CreatedAt, m.ActiveVersionId,
                _db.KbVersions.Where(v => v.KbModuleId == m.Id && v.Id == m.ActiveVersionId).Select(v => (int?)v.Version).FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<ModuleDetailResponse?> GetModuleDetailAsync(Guid moduleId)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return null;

        var versions = await _db.KbVersions.AsNoTracking().Where(v => v.KbModuleId == moduleId).ToListAsync();
        var publishStates = await _publish.StatesAsync(versions.Select(v=>v.Id));
        var moduleVersions = versions
            .Where(v => v.KbModuleId == moduleId)
            .OrderByDescending(v => v.Version)
            .Select(v => new VersionResponse(
                v.Id, v.Version, v.Status, v.AccuracyScore, v.CreatedAt, v.DeployedAt, v.IngestionStatus, v.IngestionErrorCode, publishStates.GetValueOrDefault(v.Id)?.JobId, publishStates.GetValueOrDefault(v.Id)?.State,
                module.Status=="active" && module.ActiveVersionId!=v.Id && v.CanRestore, v.CreatedBy))
            .ToList();

        return new ModuleDetailResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status, moduleVersions, module.ActiveVersionId, moduleVersions.Count, module.CreatedAt);
    }

    public async Task<Result<ModuleResponse>> CreateModuleAsync(CreateModuleRequest request, Guid? actor = null)
    {
        var code = request.Code?.Trim();
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 64)
            return Result<ModuleResponse>.Fail("Mã nhóm bắt buộc, tối đa 64 ký tự.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
            return Result<ModuleResponse>.Fail("Tên nhóm bắt buộc, tối đa 256 ký tự.");
        if (request.OwnerRole?.Length > 64)
            return Result<ModuleResponse>.Fail("Vai trò quản lý tối đa 64 ký tự.");
        // Archived groups reserve their code because SQL keeps their history and unique key.
        if (await _db.KbModules.AnyAsync(m => m.Code == code))
            return Result<ModuleResponse>.Fail("Ma module da ton tai");

        var module = KbModule.Create(TenantId, code, name, request.Description?.Trim(), request.OwnerRole);
        var initial = KbVersion.Create(module.Id, 1, string.Empty, actor);
        _db.KbModules.Add(module);
        _db.KbVersions.Add(initial);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            _db.Entry(initial).State = EntityState.Detached;
            _db.Entry(module).State = EntityState.Detached;
            return Result<ModuleResponse>.Fail("Ma module da ton tai");
        }

        return Result<ModuleResponse>.Ok(new ModuleResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status, 1, module.CreatedAt));
    }

    public async Task<Result<ModuleResponse>> UpdateModuleAsync(Guid moduleId, UpdateModuleRequest request)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<ModuleResponse>.Fail("Khong tim thay module");
        if (module.Status != "active") return Result<ModuleResponse>.Fail("module_archived");
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
            return Result<ModuleResponse>.Fail("Tên nhóm bắt buộc, tối đa 256 ký tự.");

        module.Update(name, request.Description?.Trim());
        await _moduleRepo.SaveChangesAsync();

        return Result<ModuleResponse>.Ok(new ModuleResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status,
            await _db.KbVersions.CountAsync(v => v.KbModuleId == module.Id), module.CreatedAt, module.ActiveVersionId,
            await _db.KbVersions.Where(v => v.KbModuleId == module.Id && v.Id == module.ActiveVersionId).Select(v => (int?)v.Version).FirstOrDefaultAsync()));
    }

    public async Task<Result<bool>> DeleteModuleAsync(Guid moduleId)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<bool>.Fail("Khong tim thay module");

        module.Archive();
        await _moduleRepo.SaveChangesAsync();

        return Result<bool>.Ok(true);
    }

    public async Task<Result<VersionResponse>> CreateVersionAsync(Guid moduleId, Guid? actor = null, CreateDraftRequest? request = null)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<VersionResponse>.Fail("Khong tim thay module");
        if (module.Status != "active") return Result<VersionResponse>.Fail("module_archived");

        KbVersion? source = null;
        if (request?.SourceVersionId is { } sourceId)
        {
            source = await _db.KbVersions.AsNoTracking().SingleOrDefaultAsync(v => v.Id == sourceId && v.KbModuleId == moduleId && v.DeletedAt == null);
            if (source is null) return Result<VersionResponse>.Fail("Khong tim thay version");
            if (request.ExpectedChecksum is not { Length: 64 } || !request.ExpectedChecksum.All(char.IsAsciiHexDigit))
                return Result<VersionResponse>.Fail("draft_invalid_request");
            if (source.DeployedAt is null || source.PublishJobId is not null || source.IngestionStatus is "pending" or "failed")
                return Result<VersionResponse>.Fail("version_locked");
            if (!EmbeddingIdentity.Hash(source.ContentMd).Equals(request.ExpectedChecksum, StringComparison.OrdinalIgnoreCase))
                return Result<VersionResponse>.Fail("draft_conflict");
        }
        else if (request?.ExpectedChecksum is not null) return Result<VersionResponse>.Fail("draft_invalid_request");
        KbVersion newVersion;
        try { newVersion = await _versions.CreateAsync(TenantId, moduleId, source?.ContentMd ?? string.Empty, actor,
            sourceVersionId: source?.Id, sourceChecksum: source is null ? null : EmbeddingIdentity.Hash(source.ContentMd).ToLowerInvariant()); }
        catch (KeyNotFoundException) { return Result<VersionResponse>.Fail("module_archived"); }

        return Result<VersionResponse>.Ok(new VersionResponse(
            newVersion.Id, newVersion.Version, newVersion.Status, newVersion.AccuracyScore, newVersion.CreatedAt, null, CreatedBy: newVersion.CreatedBy));
    }

    public async Task<Result<VersionDetailResponse>> GetVersionAsync(Guid versionId)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionDetailResponse>.Fail("Khong tim thay version");

        var publish = (await _publish.StatesAsync([versionId])).GetValueOrDefault(versionId);
        var module = await _moduleRepo.GetByIdAsync(version.KbModuleId);
        return Result<VersionDetailResponse>.Ok(new VersionDetailResponse(
            version.Id, version.Version, version.ContentMd, version.Status, version.AccuracyScore, version.CreatedAt,
            version.IngestionStatus, version.IngestionErrorCode, version.ContentChecksum?.ToLowerInvariant() ?? PharmaChat.Infrastructure.Rag.EmbeddingIdentity.Hash(version.ContentMd), publish?.JobId, publish?.State,
            module?.Status=="active" && module.ActiveVersionId!=version.Id && version.CanRestore, version.CreatedBy, version.DeployedAt,
            module?.Status == "active" && module.ActiveVersionId != version.Id && version.DeletedAt is null && version.CanEdit,
            version.UpdatedAt, version.UpdatedBy, version.SourceVersionId,
            version.SourceVersionId is null ? null : await _db.KbVersions.Where(v => v.Id == version.SourceVersionId && v.KbModuleId == version.KbModuleId).Select(v => (int?)v.Version).SingleOrDefaultAsync(),
            version.SourceChecksum?.ToLowerInvariant(), version.BaseVersionId));
    }

    public async Task<Result<VersionDetailResponse>> UpdateVersionContentAsync(Guid versionId, string contentMd, string? expectedChecksum, Guid? actor = null)
    {
        if (contentMd is null || expectedChecksum is not { Length: 64 } || !expectedChecksum.All(char.IsAsciiHexDigit))
            return Result<VersionDetailResponse>.Fail("draft_invalid_request");
        return await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = _db.Database.IsSqlServer() ? await _db.Database.BeginTransactionAsync() : null;
            // Use the same lock order as publish acceptance; validate and save one snapshot.
            var version = tx is null ? await _db.KbVersions.SingleOrDefaultAsync(v => v.Id == versionId)
                : await _db.KbVersions.FromSqlInterpolated($"SELECT * FROM kb_versions WITH(UPDLOCK,HOLDLOCK) WHERE id={versionId}").SingleOrDefaultAsync();
            var module = version is null ? null : tx is null ? await _moduleRepo.GetByIdAsync(version.KbModuleId)
                : await _db.KbModules.FromSqlInterpolated($"SELECT * FROM kb_modules WITH(UPDLOCK,HOLDLOCK) WHERE id={version.KbModuleId}").SingleOrDefaultAsync();
            if (version is null || module is null || version.DeletedAt is not null)
                return Result<VersionDetailResponse>.Fail("Khong tim thay version");
            if (module.Status != "active") return Result<VersionDetailResponse>.Fail("module_archived");
            if (module.DeletedAt is not null) return Result<VersionDetailResponse>.Fail("Khong tim thay version");
            if (module.ActiveVersionId == versionId || !version.CanEdit)
                return Result<VersionDetailResponse>.Fail("version_locked");
            if (!EmbeddingIdentity.Hash(version.ContentMd).Equals(expectedChecksum, StringComparison.OrdinalIgnoreCase))
                return Result<VersionDetailResponse>.Fail("draft_conflict");
            version.UpdateContent(contentMd, actor);
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Result<VersionDetailResponse>.Fail("draft_conflict"); }
            var result = await GetVersionAsync(versionId);
            if (tx is not null) await tx.CommitAsync();
            return result;
        });
    }

    public async Task<KbCompareResponse?> CompareAsync(Guid moduleId, Guid from, Guid to, CancellationToken ct = default)
    {
        if (!await _db.KbModules.AsNoTracking().AnyAsync(m => m.Id == moduleId && m.TenantId == TenantId && m.DeletedAt == null, ct))
            return null;
        var versions = await _db.KbVersions.AsNoTracking()
            .Where(v => v.KbModuleId == moduleId && v.DeletedAt == null && (v.Id == from || v.Id == to))
            .ToListAsync(ct);
        var source = versions.SingleOrDefault(v => v.Id == from);
        var target = versions.SingleOrDefault(v => v.Id == to);
        if (source is null || target is null) return null;

        return new KbCompareResponse(moduleId,
            new(source.Id, source.Version, source.ContentMd, EmbeddingIdentity.Hash(source.ContentMd).ToLowerInvariant()),
            new(target.Id, target.Version, target.ContentMd, EmbeddingIdentity.Hash(target.ContentMd).ToLowerInvariant()),
            !string.Equals(source.ContentMd, target.ContentMd, StringComparison.Ordinal),
            KbVersionDiff.Build(source.ContentMd, target.ContentMd));
    }

    public Task<Result<PublishVersionResponse>> DeployVersionAsync(Guid versionId, PublishVersionRequest request,
        Guid? actor = null, CancellationToken ct = default) => _publish.EnqueueAsync(versionId,request,actor,ct);

    public Task<Result<PublishVersionResponse>> RestoreVersionAsync(Guid versionId, PublishVersionRequest request,
        Guid? actor = null, CancellationToken ct = default) => _publish.EnqueueAsync(versionId,request,actor,ct,"restore");
}
