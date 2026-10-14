using Microsoft.Playwright;
using Xunit;

namespace PharmaChat.E2E.Tests.KnowledgeBase;

[Collection("Playwright")]
public sealed class KbManagementTests
{
    private readonly IBrowser _browser;

    public KbManagementTests(PlaywrightFixture fixture) => _browser = fixture.Browser;

    private async Task<IPage> LoginAsAdminAsync()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/login");
        await page.FillAsync("input[type='email']", "admin@huyensongkhoe.com");
        await page.FillAsync("input[type='password']", "admin123");
        await page.ClickAsync("button[type='submit']");
        await page.WaitForURLAsync("**/", new PageWaitForURLOptions { Timeout = 10000 });
        return page;
    }

    [Fact]
    public async Task AdminKB_ShouldDisplayModuleList()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var content = await page.ContentAsync();
        content.Should().ContainAny("KB", "Knowledge", "Module", "San pham");
        await page.CloseAsync();
    }

    [Fact]
    public async Task AdminKB_ShouldHaveCreateModuleButton()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var createBtn = await page.QuerySelectorAsync("button:has-text('Tao'), button:has-text('Create'), button:has-text('Them')");
        createBtn.Should().NotBeNull("Create module button should exist");
        await page.CloseAsync();
    }

    [Fact]
    public async Task AdminKB_ShouldShowVersionList()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var content = await page.ContentAsync();
        content.Should().ContainAny("Version", "version", "Phien ban", "Draft", "Deployed");
        await page.CloseAsync();
    }

    [Fact]
    public async Task AdminMeta_ShouldShowConnectionStatus()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var metaTab = await page.QuerySelectorAsync("button:has-text('Meta'), [role='tab']:has-text('Meta'), a:has-text('Meta')");
        if (metaTab != null)
        {
            await metaTab.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
        var content = await page.ContentAsync();
        content.Should().ContainAny("Meta", "Facebook", "Connect", "disconnect");
        await page.CloseAsync();
    }

    [Fact]
    public async Task AdminUsers_ShouldShowRegisterForm()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var usersTab = await page.QuerySelectorAsync("button:has-text('User'), button:has-text('Nguoi dung'), [role='tab']:has-text('User')");
        if (usersTab != null)
        {
            await usersTab.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
        var content = await page.ContentAsync();
        content.Should().ContainAny("User", "Nguoi dung", "Register", "Dang ky", "email");
        await page.CloseAsync();
    }
}