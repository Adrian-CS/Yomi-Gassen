using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace YomiGassen.E2E.Tests;

/// <summary>Un jugador en su propio navegador, sin nada guardado de otros.</summary>
public sealed class GamePage(IPage page)
{
    private static readonly Lazy<Dictionary<string, string>> Readings = new(() => File
        .ReadLines(Path.Combine(AppContext.BaseDirectory, "words-sample.jsonl"))
        .Select(line => JsonDocument.Parse(line).RootElement)
        .Where(word => !word.TryGetProperty("Category", out _)) // solo las generales
        .ToDictionary(
            w => w.GetProperty("Surface").GetString()!,
            w => w.GetProperty("Readings")[0].GetString()!));

    public IPage Page => page;

    public static async Task<GamePage> OpenAsync(IBrowser browser, string name)
    {
        var context = await browser.NewContextAsync(new() { BaseURL = E2EFactAttribute.BaseUrl, Locale = "es-ES" });
        var game = new GamePage(await context.NewPageAsync());
        await game.Page.GotoAsync("/");
        await game.Page.GetByLabel("Tu nombre").FillAsync(name, new() { Timeout = 30_000 });
        return game;
    }

    public Task ClickAsync(string button) => page.GetByRole(AriaRole.Button, new() { Name = button, Exact = true }).ClickAsync();

    /// <summary>Espera a que empiece la ronda, escribe la lectura y la envía.</summary>
    public async Task SolveRoundAsync(int number)
    {
        await Expect(page.Locator(".meta")).ToContainTextAsync($"Ronda {number}", new() { Timeout = 20_000 });
        var word = await page.Locator(".round .word").InnerTextAsync();
        var input = page.Locator(".answer input");
        await input.FillAsync(Readings.Value[word]);
        await input.PressAsync("Enter");
        await Expect(page.Locator(".solved, .reading").First).ToBeVisibleAsync();
    }
}
