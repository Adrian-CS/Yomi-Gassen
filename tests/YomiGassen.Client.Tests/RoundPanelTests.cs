using Bunit;
using Microsoft.Extensions.DependencyInjection;
using YomiGassen.Client.Components;
using YomiGassen.Client.Game;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Tests;

public class RoundPanelTests : BunitContext
{
    private sealed class FakeBrowser : IBrowser
    {
        public ValueTask<string?> LoadAsync(string key) => new((string?)null);
        public ValueTask SaveAsync(string key, string value) => default;
        public ValueTask<bool> IsTouchAsync() => new(false);
        public ValueTask<bool> CopyAsync(string text) => new(true);
    }

    [Fact]
    public void Goes_from_answering_to_solved_to_result_to_the_next_round()
    {
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
        var game = new GameClient(new HttpClient(), new FakeBrowser());
        Services.AddSingleton(game);

        // Sin identidad todavía, el cliente es el jugador con id vacío.
        var room = new RoomView("ABC234", RoomState.Round, new RoomSettings(), Guid.Empty,
            [new(Guid.Empty, "Ana", null, false, true, 0)]);
        var first = new RoundView(1, 1, "素人", 3, game.ServerNowMs + 9000);
        game.State.Apply(first);
        var panel = Render<RoundPanel>(p => p.Add(c => c.Room, room).Add(c => c.Round, first));
        Assert.Single(panel.FindAll(".answer"));
        Assert.Single(panel.FindAll(".timebar"));

        game.State.Apply(new SolveView(1, Guid.Empty, 1, 205));
        panel.Render();
        Assert.Empty(panel.FindAll(".answer"));
        Assert.Contains("205", panel.Find(".solved").TextContent);

        game.State.Apply(new RoundResult(1, ["しろうと"], "amateur", []));
        panel.Render();
        Assert.Equal("しろうと", panel.Find(".reading").TextContent);
        Assert.Empty(panel.FindAll(".timebar"));

        var second = new RoundView(2, 2, "市場", 1, game.ServerNowMs + 9000);
        game.State.Apply(second);
        panel.Render(p => p.Add(c => c.Round, second));
        Assert.Equal("市場", panel.Find(".word").TextContent);
        Assert.Single(panel.FindAll(".answer"));
    }
}
