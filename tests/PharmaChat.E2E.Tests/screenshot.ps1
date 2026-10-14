# Quick Playwright screenshot script
cd "C:\Users\Admin\Documents\hoc\Duoc pham\PharmaChat\tests\PharmaChat.E2E.Tests"

# Use dotnet script to run Playwright
$script = @"
using Microsoft.Playwright;
using System.Threading.Tasks;

var playwright = await Playwright.CreateAsync();
var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
var page = await browser.NewPageAsync();
await page.GotoAsync("http://localhost:3001/");
await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
await page.ScreenshotAsync(new PageScreenshotOptions { Path = "C:/Users/Admin/Documents/hoc/Duoc pham/PharmaChat/screenshot.png", FullPage = true });
Console.WriteLine("Screenshot saved to screenshot.png");
await browser.CloseAsync();
playwright.Dispose();
"@

dotnet script $script 2>&1