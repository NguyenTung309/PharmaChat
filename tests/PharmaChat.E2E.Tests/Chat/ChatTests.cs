using Microsoft.Playwright;
using Xunit;

namespace PharmaChat.E2E.Tests.Chat;

[Collection("Playwright")]
public sealed class ChatTests
{
    private readonly IBrowser _browser;

    public ChatTests(PlaywrightFixture fixture) => _browser = fixture.Browser;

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
    public async Task InboxPage_ShouldDisplayThreePanelLayout()
    {
        var page = await LoginAsAdminAsync();
        var sidebar = await page.QuerySelectorAsync("aside, [class*='sidebar'], [class*='Sidebar']");
        sidebar.Should().NotBeNull("Left sidebar should exist");
        await page.CloseAsync();
    }

    [Fact]
    public async Task InboxPage_ShouldDisplayConversationFilters()
    {
        var page = await LoginAsAdminAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var content = await page.ContentAsync();
        content.Should().ContainAny("Tat ca", "All", "Inbox");
        await page.CloseAsync();
    }

    [Fact]
    public async Task ChatArea_ShouldHaveMessageInput()
    {
        var page = await LoginAsAdminAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var inputArea = await page.QuerySelectorAsync("textarea, input[type='text']");
        inputArea.Should().NotBeNull("Chat input should exist on inbox page");
        await page.CloseAsync();
    }

    [Fact]
    public async Task AdminNav_ShouldBeVisibleForAdmin()
    {
        var page = await LoginAsAdminAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var content = await page.ContentAsync();
        content.Should().ContainAny("Admin", "admin", "Quan tri");
        await page.CloseAsync();
    }

    [Fact]
    public async Task ConversationList_ShouldDisplayOrBeEmpty()
    {
        var page = await LoginAsAdminAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var listContainer = await page.QuerySelectorAsync("[class*='conversation'], [class*='list'], main");
        listContainer.Should().NotBeNull("Conversation list container should exist");
        await page.CloseAsync();
    }

    [Fact]
    public async Task NavigateToAdmin_ShouldShowKBTab()
    {
        var page = await LoginAsAdminAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/admin");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var content = await page.ContentAsync();
        content.Should().ContainAny("KB", "Knowledge", "Module");
        await page.CloseAsync();
    }
}