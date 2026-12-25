using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace YomiGassen.E2E.Tests;

public class QuickMatchTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    private const int Rounds = 10;

    [E2EFact]
    public async Task Two_strangers_play_a_ranked_match_and_appear_in_the_leaderboard()
    {
        var ana = await GamePage.OpenAsync(fixture.Browser, "Ana");
        var ben = await GamePage.OpenAsync(fixture.Browser, "Ben");
        await ana.ClickAsync("Partida rápida");
        await Expect(ana.Page.GetByText("Buscando rivales")).ToBeVisibleAsync();
        await ben.ClickAsync("Partida rápida");
        await ana.Page.WaitForURLAsync("**/sala/*", new() { Timeout = 30_000 });

        for (var round = 1; round <= Rounds; round++)
        {
            await ana.SolveRoundAsync(round);
            await ben.SolveRoundAsync(round);
        }

        // Los puntos de clasificación llegan cuando la partida ya está guardada.
        var gained = ana.Page.Locator(".standings .me .up");
        await Expect(gained).ToHaveTextAsync(new Regex(@"^\+\d+$"), new() { Timeout = 20_000 });

        await ana.Page.GetByRole(AriaRole.Link, new() { Name = "Clasificación" }).ClickAsync();
        await ana.ClickAsync("Amigos");
        await Expect(ana.Page.Locator(".ranking tbody tr")).ToHaveCountAsync(2);
        await ana.Page.GetByRole(AriaRole.Link, new() { Name = "Ana", Exact = true }).ClickAsync();
        await Expect(ana.Page.Locator(".matches li")).ToContainTextAsync("Clasificatoria · 1/2");
    }
}
