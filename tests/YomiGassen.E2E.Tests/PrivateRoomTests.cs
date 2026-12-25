using static Microsoft.Playwright.Assertions;

namespace YomiGassen.E2E.Tests;

public class PrivateRoomTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public async Task Two_browsers_share_a_room_and_play_a_round()
    {
        var host = await GamePage.OpenAsync(fixture.Browser, "Ana");
        await host.ClickAsync("Crear sala");
        var code = await host.Page.Locator(".code.big").InnerTextAsync();

        var guest = await GamePage.OpenAsync(fixture.Browser, "Ben");
        await guest.Page.GetByLabel("¿Tienes un código?").FillAsync(code);
        await guest.ClickAsync("Entrar en la sala");
        await guest.ClickAsync("Estoy listo");
        await host.ClickAsync("Empezar");

        await host.SolveRoundAsync(1);
        await guest.SolveRoundAsync(1);
        foreach (var player in new[] { host, guest })
        {
            await Expect(player.Page.Locator(".reading")).ToBeVisibleAsync();
            await Expect(player.Page.Locator(".gain").Nth(1)).ToContainTextAsync("+");
        }

        // Quien recarga la página recupera su sitio y sus puntos.
        await guest.Page.ReloadAsync();
        await Expect(guest.Page.Locator(".scoreboard .me .score")).Not.ToHaveTextAsync("0", new() { Timeout = 20_000 });
    }

    [E2EFact]
    public async Task Survival_takes_lives_until_the_end()
    {
        var host = await GamePage.OpenAsync(fixture.Browser, "Ana");
        await host.ClickAsync("Crear sala");
        await host.Page.GetByLabel("Modo").SelectOptionAsync("Supervivencia");
        await host.Page.GetByLabel("Segundos por ronda").SelectOptionAsync("5");
        await host.ClickAsync("Experto");
        await host.ClickAsync("Empezar");

        await Expect(host.Page.Locator(".scoreboard .me .lives")).ToHaveAttributeAsync("aria-label", "3 vidas", new() { Timeout = 15_000 });
        await Expect(host.Page.Locator(".scoreboard .me .lives")).ToHaveAttributeAsync("aria-label", "0 vidas", new() { Timeout = 45_000 });
        await Expect(host.Page.GetByText("Resultado final")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        // La partida se guarda en segundo plano: el enlace puede tardar un momento en servir.
        await host.Page.GetByText("Ver repetición").ClickAsync();
        var reading = host.Page.Locator(".replay .reading");
        await Expect(host.Page.Locator(".replay, .panel button").First).ToBeVisibleAsync();
        if (await host.Page.GetByText("Reintentar").IsVisibleAsync())
        {
            await Task.Delay(2000);
            await host.ClickAsync("Reintentar");
        }

        await host.ClickAsync("Pausa");
        await host.Page.GetByLabel("Momento de la partida").PressAsync("End");
        await Expect(host.Page.Locator(".scoreboard .me .lives")).ToHaveAttributeAsync("aria-label", "0 vidas");
        await Expect(reading).Not.ToBeEmptyAsync();
        await host.Page.GetByLabel("Momento de la partida").PressAsync("Home");
        await Expect(host.Page.Locator(".scoreboard .me .lives")).ToHaveAttributeAsync("aria-label", "3 vidas");
    }
}
