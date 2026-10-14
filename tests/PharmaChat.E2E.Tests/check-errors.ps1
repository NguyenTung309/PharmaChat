using Microsoft.Playwright;
using System;
using System.Threading.Tasks;

var playwright = await Playwright.CreateAsync();
var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
var page = await browser.NewPageAsync();

// Listen for console messages
page.Console += (sender, e) =>
{
    Console.WriteLine($"[{e.Type}] {e.Text}");
};

// Listen for page errors
page.PageError += (sender, e) =>
{
    Console.WriteLine($"PAGE ERROR: {e}");
};

await page.GotoAsync("http://localhost:3001/");
await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
await page.WaitForTimeoutAsync(3000);

// Get page content
var content = await page.ContentAsync();
Console.WriteLine("=== PAGE CONTENT (first 2000 chars) ===");
Console.WriteLine(content.Substring(0, Math.Min(content.Length, 2000)));

await browser.CloseAsync();
playwright.Dispose();