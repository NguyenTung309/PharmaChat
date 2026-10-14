using Microsoft.Playwright;
using Xunit;

namespace PharmaChat.E2E.Tests.Auth;

[Collection("Playwright")]
public sealed class LoginTests
{
    private readonly IBrowser _browser;

    public LoginTests(PlaywrightFixture fixture) => _browser = fixture.Browser;

    [Fact]
    public async Task LoginPage_ShouldDisplayLoginForm()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/login");

        var heading = await page.TextContentAsync("h1");
        heading.Should().Be("PharmaChat");

        var emailInput = await page.QuerySelectorAsync("input[type='email']");
        emailInput.Should().NotBeNull();

        var passwordInput = await page.QuerySelectorAsync("input[type='password']");
        passwordInput.Should().NotBeNull();

        var submitBtn = await page.QuerySelectorAsync("button[type='submit']");
        submitBtn.Should().NotBeNull();

        await page.CloseAsync();
    }

    [Fact]
    public async Task Login_WithValidCredentials_ShouldRedirectToInbox()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/login");

        await page.FillAsync("input[type='email']", "admin@huyensongkhoe.com");
        await page.FillAsync("input[type='password']", "admin123");
        await page.ClickAsync("button[type='submit']");

        await page.WaitForURLAsync("**/", new PageWaitForURLOptions { Timeout = 10000 });
        page.Url.Should().EndWith("/");

        await page.CloseAsync();
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_ShouldShowError()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/login");

        await page.FillAsync("input[type='email']", "wrong@example.com");
        await page.FillAsync("input[type='password']", "wrongpassword");
        await page.ClickAsync("button[type='submit']");

        var error = await page.WaitForSelectorAsync(".bg-red-50", new PageWaitForSelectorOptions { Timeout = 10000 });
        error.Should().NotBeNull();

        var errorText = await error!.TextContentAsync();
        errorText.Should().NotBeNullOrEmpty();

        await page.CloseAsync();
    }

    [Fact]
    public async Task Unauthenticated_ShouldRedirectToLogin()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/");

        await page.WaitForURLAsync("**/login", new PageWaitForURLOptions { Timeout = 10000 });
        page.Url.Should().Contain("/login");

        await page.CloseAsync();
    }

    [Fact]
    public async Task Login_ThenLogout_ShouldReturnToLoginPage()
    {
        var page = await _browser.NewPageAsync();
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/login");

        await page.FillAsync("input[type='email']", "admin@huyensongkhoe.com");
        await page.FillAsync("input[type='password']", "admin123");
        await page.ClickAsync("button[type='submit']");
        await page.WaitForURLAsync("**/", new PageWaitForURLOptions { Timeout = 10000 });

        await page.EvaluateAsync("() => { localStorage.clear(); }");
        await page.GotoAsync($"{PlaywrightFixture.BaseUrl}/");
        await page.WaitForURLAsync("**/login", new PageWaitForURLOptions { Timeout = 10000 });
        page.Url.Should().Contain("/login");

        await page.CloseAsync();
    }
}