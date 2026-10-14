using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Infrastructure.Kb;

namespace PharmaChat.Api.Tests.KnowledgeBase;

public class SelfLearningServiceTests
{
    private readonly Guid _tenantId = Guid.NewGuid();

    private (AppDbContext context, SelfLearningService service, KbDeployService kbDeploy) CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var tenantAccessor = new TenantAccessor();
        tenantAccessor.Set(_tenantId);

        var context = new AppDbContext(options, tenantAccessor);
        context.Database.EnsureCreated();

        var httpFactory = Substitute.For<IHttpClientFactory>();
        var config = new ConfigurationBuilder().Build();
        var logger = Substitute.For<ILogger<SelfLearningService>>();

        var moduleRepo = new KbModuleRepository(context);
        var versionRepo = new Repository<KbVersion>(context);
        var kbDeploy = Substitute.For<KbDeployService>(null!, null!, null!);
        kbDeploy.EmbedAndUpsertAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(1));

        var service = new SelfLearningService(context, httpFactory, config, logger, moduleRepo, versionRepo, kbDeploy);
        return (context, service, kbDeploy);
    }

    private async Task<KbSuggestion> SeedSuggestionAsync(AppDbContext context)
    {
        var suggestion = KbSuggestion.Create(_tenantId, "faq", "Cau hoi mau", "Cau tra loi mau", 3);
        context.KbSuggestions.Add(suggestion);
        await context.SaveChangesAsync();
        return suggestion;
    }

    [Fact]
    public async Task Approve_ShouldSetStatusAndCreateKbDraftVersion()
    {
        var (context, service, kbDeploy) = CreateService();

        // Seed a "faq" module first
        var module = KbModule.Create(_tenantId, "faq", "FAQ", "FAQ module");
        context.KbModules.Add(module);
        await context.SaveChangesAsync();

        var suggestion = await SeedSuggestionAsync(context);

        var result = await service.ApproveAsync(suggestion.Id, Guid.NewGuid());

        result.Should().BeTrue();

        // Verify suggestion approved
        var updated = await context.KbSuggestions.FindAsync(suggestion.Id);
        updated!.Status.Should().Be("approved");

        // Verify KB draft version created
        var versions = await context.KbVersions.Where(v => v.KbModuleId == module.Id).ToListAsync();
        versions.Should().HaveCount(1);
        versions[0].Status.Should().Be("draft");
        versions[0].ContentMd.Should().Contain("Cau hoi mau");
        versions[0].ContentMd.Should().Contain("Cau tra loi mau");

        // Verify embed was called
        await kbDeploy.Received(1).EmbedAndUpsertAsync(
            versions[0].Id, Arg.Any<string>(), "faq", _tenantId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Approve_ShouldCreateModuleIfMissing()
    {
        // Fresh context so only this test's data exists
        var (context, service, _) = CreateService();
        var s = KbSuggestion.Create(_tenantId, "new-module", "New question", "New answer", 3);
        context.KbSuggestions.Add(s);
        await context.SaveChangesAsync();

        var result = await service.ApproveAsync(s.Id, Guid.NewGuid());
        result.Should().BeTrue();

        // Module should be created automatically
        var module = await context.KbModules.FirstOrDefaultAsync(m => m.Code == "new-module");
        module.Should().NotBeNull();
        module!.Name.Should().Be("new-module");

        // Version should exist under the new module
        var versions = await context.KbVersions.Where(v => v.KbModuleId == module.Id).ToListAsync();
        versions.Should().HaveCount(1);
    }

    [Fact]
    public async Task Approve_VersionNumberShouldIncrement()
    {
        var (context, service, _) = CreateService();

        // Seed module with existing version
        var module = KbModule.Create(_tenantId, "faq", "FAQ", null);
        context.KbModules.Add(module);
        await context.SaveChangesAsync();

        var v1 = KbVersion.Create(module.Id, 1, "Existing content");
        context.KbVersions.Add(v1);
        await context.SaveChangesAsync();

        var suggestion = await SeedSuggestionAsync(context);

        await service.ApproveAsync(suggestion.Id, Guid.NewGuid());

        var versions = await context.KbVersions.Where(v => v.KbModuleId == module.Id).ToListAsync();
        versions.Should().HaveCount(2);
        versions.Should().Contain(v => v.Version == 2);
    }

    [Fact]
    public async Task Approve_AlreadyApproved_ShouldReturnFalse()
    {
        var (context, service, _) = CreateService();
        var module = KbModule.Create(_tenantId, "faq", "FAQ", null);
        context.KbModules.Add(module);
        await context.SaveChangesAsync();

        var suggestion = await SeedSuggestionAsync(context);
        // Approve once
        await service.ApproveAsync(suggestion.Id, Guid.NewGuid());

        // Try again
        var result = await service.ApproveAsync(suggestion.Id, Guid.NewGuid());
        result.Should().BeFalse();
    }

    [Fact]
    public async Task Approve_NonExistent_ShouldReturnFalse()
    {
        var (_, service, _) = CreateService();
        var result = await service.ApproveAsync(Guid.NewGuid(), Guid.NewGuid());
        result.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ShouldModifyContent()
    {
        var (context, service, _) = CreateService();
        var suggestion = await SeedSuggestionAsync(context);

        var result = await service.UpdateAsync(
            suggestion.Id, "Updated question", "Updated answer", "chinh-sach");

        result.Should().BeTrue();

        var updated = await context.KbSuggestions.FindAsync(suggestion.Id);
        updated!.Question.Should().Be("Updated question");
        updated.SuggestedAnswer.Should().Be("Updated answer");
        updated.ModuleCode.Should().Be("chinh-sach");
    }

    [Fact]
    public async Task Update_AlreadyApproved_ShouldReturnFalse()
    {
        var (context, service, _) = CreateService();
        var module = KbModule.Create(_tenantId, "faq", "FAQ", null);
        context.KbModules.Add(module);
        await context.SaveChangesAsync();

        var suggestion = await SeedSuggestionAsync(context);
        await service.ApproveAsync(suggestion.Id, Guid.NewGuid());

        var result = await service.UpdateAsync(suggestion.Id, "Q", "A", "faq");
        result.Should().BeFalse();
    }

    [Fact]
    public async Task Update_EmptyContent_ShouldReturnFalse()
    {
        var (context, service, _) = CreateService();
        var suggestion = await SeedSuggestionAsync(context);

        var result = await service.UpdateAsync(suggestion.Id, "", "answer", "faq");
        result.Should().BeFalse();
    }

    [Fact]
    public async Task Approve_EmbedFailure_ShouldStillReturnTrue()
    {
        var (context, service, kbDeploy) = CreateService();
        var module = KbModule.Create(_tenantId, "faq", "FAQ", null);
        context.KbModules.Add(module);
        await context.SaveChangesAsync();

        kbDeploy.EmbedAndUpsertAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(new Exception("Qdrant unavailable")));

        var suggestion = await SeedSuggestionAsync(context);

        var result = await service.ApproveAsync(suggestion.Id, Guid.NewGuid());

        // Approval succeeds even when embed fails (non-blocking)
        result.Should().BeTrue();
        var updated = await context.KbSuggestions.FindAsync(suggestion.Id);
        updated!.Status.Should().Be("approved");

        // Draft version is still created
        var versions = await context.KbVersions.Where(v => v.KbModuleId == module.Id).ToListAsync();
        versions.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetSuggestions_ShouldReturnOnlyPendingWhenFiltered()
    {
        var (context, service, _) = CreateService();

        var s1 = KbSuggestion.Create(_tenantId, "faq", "Q1", "A1", 3);
        var s2 = KbSuggestion.Create(_tenantId, "faq", "Q2", "A2", 3);
        s1.Approve(Guid.NewGuid());
        context.KbSuggestions.AddRange(s1, s2);
        await context.SaveChangesAsync();

        var pending = await service.GetSuggestionsAsync(_tenantId, "pending");
        pending.Should().HaveCount(1);
        pending[0].Question.Should().Be("Q2");

        var approved = await service.GetSuggestionsAsync(_tenantId, "approved");
        approved.Should().HaveCount(1);
        approved[0].Question.Should().Be("Q1");
    }
}
