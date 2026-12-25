using YomiGassen.Client.Game;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Tests;

public class GameStateTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private readonly GameState _state = new();

    private static RoomView Room(RoomState state) =>
        new("ABC234", state, new RoomSettings(), Ana, [new(Ana, "Ana", null, false, true, 0)]);

    [Fact]
    public void Each_round_starts_clean()
    {
        _state.Apply(Room(RoomState.Round));
        _state.Apply(new RoundView(1, 1, "素人", 3, 1000));
        _state.Apply(new SolveView(1, Ana, 1, 200));
        _state.Apply(new RoundResult(1, ["しろうと"], "amateur", []));
        _state.Apply(new RoundView(2, 2, "市場", 1, 2000));

        Assert.Equal(("市場", 2000), (_state.Round!.Surface, _state.PhaseEndsAtMs));
        Assert.Empty(_state.Solves);
        Assert.Null(_state.Result);
    }

    [Fact]
    public void Ignores_solves_from_other_rounds()
    {
        _state.Apply(new RoundView(2, 2, "市場", 1, 2000));
        _state.Apply(new SolveView(1, Ana, 1, 200));
        Assert.Empty(_state.Solves);
    }

    [Fact]
    public void A_snapshot_replaces_everything()
    {
        _state.Apply(new RoundView(1, 1, "素人", 3, 1000));
        _state.Apply(new SolveView(1, Ana, 1, 200));
        _state.Apply(new RoomSnapshot(Room(RoomState.Waiting), 0, null, [], null, null));
        Assert.Null(_state.Round);
        Assert.Empty(_state.Solves);
        Assert.Equal(RoomState.Waiting, _state.Room!.State);
    }

    [Fact]
    public void A_rematch_forgets_the_previous_result()
    {
        _state.Apply(new GameResult(Guid.NewGuid(), []));
        _state.Apply(Room(RoomState.Waiting));
        Assert.Null(_state.Game);
    }

    [Fact]
    public async Task Clock_offset_uses_the_fastest_ping()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UnixEpoch.AddDays(1));
        var trips = new Queue<int>([400, 20, 300, 200, 100]);
        var offset = await ClockSync.MeasureAsync(() =>
        {
            // El viaje lento se atasca entero a la vuelta, lo que falsearía la estimación.
            var server = time.GetUtcNow().ToUnixTimeMilliseconds() + 5000;
            var trip = trips.Dequeue();
            time.Advance(TimeSpan.FromMilliseconds(trip));
            return Task.FromResult(server);
        }, time);
        Assert.InRange(offset, 4980, 5000);
    }
}
