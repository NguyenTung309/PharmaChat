using Microsoft.Playwright;
using System;
using System.Threading.Tasks;

var playwright = await Playwright.CreateAsync();
var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
var page = await browser.NewPageAsync();

page.Console += (sender, e) =>
{
    Console.WriteLine($"[CONSOLE {e.Type}] {e.Text}");
};

page.PageError += (sender, e) =>
{
    Console.WriteLine($"PAGE ERROR: {e}");
};

await page.GotoAsync("http://localhost:3001/");
await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
await page.WaitForTimeoutAsync(3000);

var bodyText = await page.EvalOnSelectorAsync<string>("body", "el => el.innerText");
Console.WriteLine("=== BODY TEXT ===");
Console.WriteLine(bodyText);

var html = await page.EvalOnSelectorAsync<string>("#app", "el => el.innerHTML");
Console.WriteLine("=== #app INNER HTML (first 500) ===");
Console.WriteLine(html.Substring(0, Math.Min(html.Length, 500)));

await browser.CloseAsync();
playwright.Dispose();