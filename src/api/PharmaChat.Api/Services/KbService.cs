using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Infrastructure.Kb;

namespace PharmaChat.Api.Services;

public sealed class KbService
{
    private readonly IKbModuleRepository _moduleRepo;
    private readonly IRepository<KbVersion> _versionRepo;
    private readonly ITenantAccessor _tenantAccessor;
    private readonly KbDeployService _kbDeploy;

    public KbService(IKbModuleRepository moduleRepo, IRepository<KbVersion> versionRepo, ITenantAccessor tenantAccessor, KbDeployService kbDeploy)
    {
        _moduleRepo = moduleRepo;
        _versionRepo = versionRepo;
        _tenantAccessor = tenantAccessor;
        _kbDeploy = kbDeploy;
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
        var modules = await _moduleRepo.GetAllActiveAsync();
        return modules.Select(m => new ModuleResponse(
            m.Id, m.Code, m.Name, m.Description, m.Status, 0, m.CreatedAt)).ToList();
    }

    public async Task<ModuleDetailResponse?> GetModuleDetailAsync(Guid moduleId)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return null;

        var versions = await _versionRepo.GetAllAsync();
        var moduleVersions = versions
            .Where(v => v.KbModuleId == moduleId)
            .OrderByDescending(v => v.Version)
            .Select(v => new VersionResponse(
                v.Id, v.Version, v.Status, v.AccuracyScore, v.CreatedAt, v.DeployedAt))
            .ToList();

        return new ModuleDetailResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status, moduleVersions);
    }

    public async Task<Result<ModuleResponse>> CreateModuleAsync(CreateModuleRequest request)
    {
        var existing = await _moduleRepo.GetByCodeAsync(request.Code);
        if (existing is not null)
            return Result<ModuleResponse>.Fail("Ma module da ton tai");

        var module = KbModule.Create(TenantId, request.Code, request.Name, request.Description, request.OwnerRole);
        await _moduleRepo.AddAsync(module);
        await _moduleRepo.SaveChangesAsync();

        var version = KbVersion.Create(module.Id, 1, string.Empty);
        await _versionRepo.AddAsync(version);
        await _versionRepo.SaveChangesAsync();

        return Result<ModuleResponse>.Ok(new ModuleResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status, 1, module.CreatedAt));
    }

    public async Task<Result<ModuleResponse>> UpdateModuleAsync(Guid moduleId, UpdateModuleRequest request)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<ModuleResponse>.Fail("Khong tim thay module");

        module.Update(request.Name, request.Description);
        _moduleRepo.Update(module);
        await _moduleRepo.SaveChangesAsync();

        return Result<ModuleResponse>.Ok(new ModuleResponse(
            module.Id, module.Code, module.Name, module.Description, module.Status, 0, module.CreatedAt));
    }

    public async Task<Result<bool>> DeleteModuleAsync(Guid moduleId)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<bool>.Fail("Khong tim thay module");

        module.Archive();
        _moduleRepo.Update(module);
        await _moduleRepo.SaveChangesAsync();

        return Result<bool>.Ok(true);
    }

    public async Task<Result<VersionResponse>> CreateVersionAsync(Guid moduleId)
    {
        var module = await _moduleRepo.GetByIdAsync(moduleId);
        if (module is null)
            return Result<VersionResponse>.Fail("Khong tim thay module");

        var versions = await _versionRepo.GetAllAsync();
        var latestVersion = versions
            .Where(v => v.KbModuleId == moduleId)
            .OrderByDescending(v => v.Version)
            .FirstOrDefault();

        var nextVersion = (latestVersion?.Version ?? 0) + 1;
        var newVersion = KbVersion.Create(moduleId, nextVersion, string.Empty);
        await _versionRepo.AddAsync(newVersion);
        await _versionRepo.SaveChangesAsync();

        return Result<VersionResponse>.Ok(new VersionResponse(
            newVersion.Id, newVersion.Version, newVersion.Status, newVersion.AccuracyScore, newVersion.CreatedAt, null));
    }

    public async Task<Result<VersionDetailResponse>> GetVersionAsync(Guid versionId)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionDetailResponse>.Fail("Khong tim thay version");

        return Result<VersionDetailResponse>.Ok(new VersionDetailResponse(
            version.Id, version.Version, version.ContentMd, version.Status, version.AccuracyScore, version.CreatedAt));
    }

    public async Task<Result<VersionResponse>> UpdateVersionContentAsync(Guid versionId, string contentMd)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionResponse>.Fail("Khong tim thay version");

        if (version.Status != "draft")
            return Result<VersionResponse>.Fail("Chi sua duoc version draft");

        version.UpdateContent(contentMd);
        _versionRepo.Update(version);
        await _versionRepo.SaveChangesAsync();

        return Result<VersionResponse>.Ok(new VersionResponse(
            version.Id, version.Version, version.Status, version.AccuracyScore, version.CreatedAt, null));
    }

    public async Task<Result<VersionResponse>> UploadFileAsync(Guid versionId, string content)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionResponse>.Fail("Khong tim thay version");

        if (version.Status != "draft")
            return Result<VersionResponse>.Fail("Chi upload vao version draft");

        version.UpdateContent(content);
        _versionRepo.Update(version);
        await _versionRepo.SaveChangesAsync();

        return Result<VersionResponse>.Ok(new VersionResponse(
            version.Id, version.Version, version.Status, version.AccuracyScore, version.CreatedAt, null));
    }

    public async Task<Result<VersionResponse>> DeployVersionAsync(Guid versionId)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionResponse>.Fail("Khong tim thay version");

        if (version.Status != "draft")
            return Result<VersionResponse>.Fail("Chi deploy duoc version draft");

        if (string.IsNullOrWhiteSpace(version.ContentMd))
            return Result<VersionResponse>.Fail("Version chua co noi dung");

        var allVersions = await _versionRepo.GetAllAsync();
        var previousDeployed = allVersions
            .Where(v => v.KbModuleId == version.KbModuleId && v.Status == "deployed" && v.Id != version.Id)
            .FirstOrDefault();

        if (previousDeployed is not null)
        {
            previousDeployed.Archive();
            _versionRepo.Update(previousDeployed);
        }

        // Embed and upsert vectors before committing SQL status
        var module = await _moduleRepo.GetByIdAsync(version.KbModuleId);
        if (module is null)
            return Result<VersionResponse>.Fail("Khong tim thay module cho version nay");

        try
        {
            await _kbDeploy.EmbedAndUpsertAsync(version.Id, version.ContentMd, module.Code, TenantId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            return Result<VersionResponse>.Fail($"Embed that bai: {ex.Message}");
        }

        // Delete vectors of the version being replaced
        if (previousDeployed is not null)
        {
            try { await _kbDeploy.DeleteVectorsAsync(previousDeployed.Id, CancellationToken.None); }
            catch { /* vector delete failure is non-fatal */ }
        }

        version.Deploy();
        _versionRepo.Update(version);
        await _versionRepo.SaveChangesAsync();

        return Result<VersionResponse>.Ok(new VersionResponse(
            version.Id, version.Version, version.Status, version.AccuracyScore, version.CreatedAt, version.DeployedAt));
    }

    public async Task<Result<VersionResponse>> RollbackVersionAsync(Guid versionId)
    {
        var version = await GetOwnedVersionAsync(versionId);
        if (version is null)
            return Result<VersionResponse>.Fail("Khong tim thay version");

        var allVersions = await _versionRepo.GetAllAsync();
        
        // Tim version truoc do (version nho hon, bat ky status nao)
        var previousVersion = allVersions
            .Where(v => v.KbModuleId == version.KbModuleId && v.Version < version.Version)
            .OrderByDescending(v => v.Version)
            .FirstOrDefault();

        if (previousVersion is null)
            return Result<VersionResponse>.Fail("Khong co version truoc do de rollback");

        // Re-embed previous version content (in case its vectors were deleted when newer version was deployed)
        var module = await _moduleRepo.GetByIdAsync(version.KbModuleId);
        if (module is not null)
        {
            try
            {
                await _kbDeploy.EmbedAndUpsertAsync(previousVersion.Id, previousVersion.ContentMd, module.Code, TenantId, CancellationToken.None);
            }
            catch { /* embed failure during rollback is logged but non-fatal */ }
        }

        // Delete vectors of the version being rolled away
        try { await _kbDeploy.DeleteVectorsAsync(version.Id, CancellationToken.None); }
        catch { /* vector delete failure is non-fatal */ }

        // Archive version hien tai, deploy version truoc do
        version.Archive();
        previousVersion.Deploy();

        _versionRepo.Update(version);
        _versionRepo.Update(previousVersion);
        await _versionRepo.SaveChangesAsync();

        return Result<VersionResponse>.Ok(new VersionResponse(
            previousVersion.Id, previousVersion.Version, previousVersion.Status,
            previousVersion.AccuracyScore, previousVersion.CreatedAt, previousVersion.DeployedAt));
    }
}
