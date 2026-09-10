using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Domain.KnowledgeBase;

namespace PharmaChat.Api.Tests.KnowledgeBase;

public class KbServiceTests
{
    private readonly Guid _tenantId = Guid.NewGuid();

    private (AppDbContext context, KbService kbService) CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var tenantAccessor = new TenantAccessor();
        tenantAccessor.Set(_tenantId);

        var context = new AppDbContext(options, tenantAccessor);
        context.Database.EnsureCreated();

        var moduleRepo = new KbModuleRepository(context);
        var versionRepo = new Repository<KbVersion>(context);
        var kbService = new KbService(moduleRepo, versionRepo, tenantAccessor);

        return (context, kbService);
    }

    [Fact]
    public async Task CreateModule_ShouldCreateModuleWithFirstVersion()
    {
        var (context, kbService) = CreateService();
        var request = new CreateModuleRequest("KB-01", "San pham", "Mo ta san pham", null);

        var result = await kbService.CreateModuleAsync(request);

        result.IsError.Should().BeFalse();
        result.Value.Should().NotBeNull();
        result.Value!.Code.Should().Be("KB-01");
        result.Value.Name.Should().Be("San pham");
        result.Value.VersionCount.Should().Be(1);
    }

    [Fact]
    public async Task CreateModule_DuplicateCode_ShouldReturnError()
    {
        var (context, kbService) = CreateService();
        var request = new CreateModuleRequest("KB-01", "San pham", null, null);
        await kbService.CreateModuleAsync(request);

        var result = await kbService.CreateModuleAsync(request);

        result.IsError.Should().BeTrue();
        result.Error.Should().Be("Ma module da ton tai");
    }

    [Fact]
    public async Task GetModules_ShouldReturnAllModules()
    {
        var (context, kbService) = CreateService();
        await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module 1", null, null));
        await kbService.CreateModuleAsync(new CreateModuleRequest("KB-02", "Module 2", null, null));

        var result = await kbService.GetModulesAsync();

        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task UpdateModule_ShouldUpdateName()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Old Name", null, null));
        var moduleId = createResult.Value!.Id;

        var result = await kbService.UpdateModuleAsync(moduleId, new UpdateModuleRequest("New Name", null));

        result.IsError.Should().BeFalse();
        result.Value!.Name.Should().Be("New Name");
    }

    [Fact]
    public async Task DeleteModule_ShouldArchive()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;

        var result = await kbService.DeleteModuleAsync(moduleId);

        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task CreateVersion_ShouldIncrementVersion()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;

        var v2 = await kbService.CreateVersionAsync(moduleId);
        var v3 = await kbService.CreateVersionAsync(moduleId);

        v2.Value!.Version.Should().Be(2);
        v3.Value!.Version.Should().Be(3);
    }

    [Fact]
    public async Task UpdateVersion_DraftOnly_ShouldSucceed()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;
        var versions = (await kbService.GetModuleDetailAsync(moduleId))!.Versions;
        var versionId = versions.First().Id;

        var result = await kbService.UpdateVersionContentAsync(versionId, "# Noi dung");

        result.IsError.Should().BeFalse();
    }

    [Fact]
    public async Task Deploy_ShouldUpdateStatus()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;
        var versions = (await kbService.GetModuleDetailAsync(moduleId))!.Versions;
        var versionId = versions.First().Id;
        await kbService.UpdateVersionContentAsync(versionId, "# Noi dung deploy");

        var result = await kbService.DeployVersionAsync(versionId);

        result.IsError.Should().BeFalse();
        result.Value!.Status.Should().Be("deployed");
    }

    [Fact]
    public async Task Deploy_NotDraft_ShouldFail()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;
        var versions = (await kbService.GetModuleDetailAsync(moduleId))!.Versions;
        var versionId = versions.First().Id;
        await kbService.UpdateVersionContentAsync(versionId, "# Noi dung");
        await kbService.DeployVersionAsync(versionId);

        var result = await kbService.DeployVersionAsync(versionId);

        result.IsError.Should().BeTrue();
        result.Error.Should().Contain("draft");
    }

    [Fact]
    public async Task Rollback_ShouldSwapVersions()
    {
        var (context, kbService) = CreateService();
        var createResult = await kbService.CreateModuleAsync(new CreateModuleRequest("KB-01", "Module", null, null));
        var moduleId = createResult.Value!.Id;
        var versions = (await kbService.GetModuleDetailAsync(moduleId))!.Versions;
        var v1Id = versions.First().Id;
        await kbService.UpdateVersionContentAsync(v1Id, "# Version 1");
        await kbService.DeployVersionAsync(v1Id);

        var v2 = await kbService.CreateVersionAsync(moduleId);
        await kbService.UpdateVersionContentAsync(v2.Value!.Id, "# Version 2");
        await kbService.DeployVersionAsync(v2.Value!.Id);

        var result = await kbService.RollbackVersionAsync(v2.Value!.Id);

        // Debug: xem error message
        if (result.IsError)
        {
            // Log error de debug
            Console.WriteLine($"Rollback error: {result.Error}");
        }

        result.IsError.Should().BeFalse($"Error: {result.Error}");
        result.Value!.Version.Should().Be(1);
        result.Value!.Status.Should().Be("deployed");
    }
}
