using Microsoft.Extensions.Time.Testing;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Core.Tests;

public class SurvivalTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly Guid _ana = Guid.NewGuid();
    private readonly Guid _ben = Guid.NewGuid();
    private readonly Guid _eva = Guid.NewGuid();
    private readonly Room _room;

    public SurvivalTests()
    {
        _room = new Room(_time, _ana, "Ana", new RoomSettings { Mode = GameMode.Survival });
        foreach (var (id, name) in new[] { (_ben, "Ben"), (_eva, "Eva") })
        {
            _room.Join(id, name);
            _room.SetReady(id, true);
        }

        Assert.Equal(RoomError.None, _room.Start(_ana, TestData.Words(SurvivalRules.MaxRounds)));
        Wait(3);
    }

    private void Wait(double seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        _room.Tick();
    }

    /// <summary>Juega una ronda en la que solo aciertan los indicados y pasa a la siguiente.</summary>
    private void PlayRound(params Guid[] solvers)
    {
        Assert.Equal(RoomState.Round, _room.State);
        var reading = _room.CurrentWord!.Readings[0];
        foreach (var player in solvers)
        {
            Assert.Equal(AnswerOutcome.Correct, _room.SubmitAnswer(player, _room.RoundId, reading));
        }

        while (_room.State == RoomState.Round)
        {
            Wait(0.5);
        }

        Wait(5);
    }

    private int? Lives(Guid id) => _room.Players.Single(p => p.Id == id).Lives;

    [Fact]
    public void Last_player_standing_wins_even_with_fewer_points()
    {
        PlayRound(_ben, _eva, _ana);
        PlayRound(_ben, _ana);
        PlayRound(_ben, _ana);
        Assert.Equal((3, 3, 1), (Lives(_ana), Lives(_ben), Lives(_eva)));
        PlayRound(_ana);
        Assert.Equal((0, 2), (Lives(_eva), Lives(_ben)));

        Assert.Equal(AnswerOutcome.Rejected, _room.SubmitAnswer(_eva, _room.RoundId, _room.CurrentWord!.Readings[0]));
        PlayRound(_ana);
        PlayRound(_ana);
        Assert.Equal(RoomState.Finished, _room.State);
        Assert.Equal([(_ana, 1), (_ben, 2), (_eva, 3)], _room.GetStandings().Select(s => (s.PlayerId, s.Rank)));
    }

    [Fact]
    public void Falling_together_is_decided_by_points()
    {
        PlayRound(_ben, _eva, _ana);
        PlayRound();
        PlayRound();
        PlayRound();
        Assert.Equal(RoomState.Finished, _room.State);
        Assert.Equal([_ben, _eva, _ana], _room.GetStandings().Select(s => s.PlayerId));
    }

    [Fact]
    public void The_round_does_not_wait_for_the_eliminated()
    {
        PlayRound(_ana, _ben);
        PlayRound(_ana, _ben);
        PlayRound(_ana, _ben);
        var reading = _room.CurrentWord!.Readings[0];
        _room.SubmitAnswer(_ana, _room.RoundId, reading);
        _room.SubmitAnswer(_ben, _room.RoundId, reading);
        Assert.Equal(RoomState.RoundEnd, _room.State);
        Assert.Empty(((RoundEnded)_room.Events[^1]).Missed);
    }

    [Fact]
    public void Whoever_does_not_come_back_is_eliminated()
    {
        _room.Disconnect(_eva);
        _room.Disconnect(_ben);
        PlayRound(_ana);
        while (_room.State != RoomState.Finished)
        {
            Wait(1);
        }

        Assert.Equal(_ana, ((GameEnded)_room.Events[^1]).Standings[0].PlayerId);
        Assert.InRange(_room.RoundNumber, 3, 4);
    }

    [Fact]
    public void A_rematch_restores_lives()
    {
        PlayRound();
        PlayRound();
        PlayRound();
        Assert.Equal(RoomError.None, _room.Rematch(_ana));
        Assert.All(_room.Players, p => Assert.Null(p.Lives));
        _room.SetReady(_ben, true);
        _room.SetReady(_eva, true);
        _room.Start(_ana, TestData.Words(SurvivalRules.MaxRounds));
        Assert.All(_room.Players, p => Assert.Equal((3, true), (p.Lives, p.IsAlive)));
    }

    [Fact]
    public void Rounds_get_harder_and_shorter()
    {
        var settings = new RoomSettings { Mode = GameMode.Survival };
        Assert.Equal([1, 1, 2, 2, 3], Enumerable.Range(1, 5).Select(SurvivalRules.LevelOf));
        Assert.Equal((6, 6), settings.Levels(30));
        Assert.Equal([10, 9.5, 5, 5], new[] { 1, 2, 11, 30 }.Select(r => settings.RoundTime(r).TotalSeconds));
    }

    [Fact]
    public void Ends_when_only_bots_are_left()
    {
        var human = Guid.NewGuid();
        var room = new Room(_time, human, "Ana", new RoomSettings { Mode = GameMode.Survival });
        room.AddBot(human, Guid.NewGuid(), "Uno", BotDifficulty.Expert);
        room.AddBot(human, Guid.NewGuid(), "Dos", BotDifficulty.Expert);
        room.Start(human, TestData.Words(SurvivalRules.MaxRounds));
        var session = new GameSession(room, _time, 5);
        while (room.State != RoomState.Finished)
        {
            _time.SetUtcNow(session.NextDue!.Value);
            session.Advance();
        }

        Assert.Equal(3, room.RoundNumber);
        Assert.Equal(human, room.GetStandings()[^1].PlayerId);
    }

    [Fact]
    public void Ranked_rooms_start_alone_and_have_no_host()
    {
        var settings = new RoomSettings { Rounds = 5 };
        var room = Room.CreateRanked(_time, [(_ana, "Ana"), (_ben, "Ben")], settings, TestData.Words(5));
        Assert.Equal(RoomError.None, room.Reconnect(_ana));
        _time.Advance(Room.RankedCountdownTime);
        room.Tick();
        Assert.Equal(RoomState.Round, room.State);
        Assert.Equal(AnswerOutcome.Correct, room.SubmitAnswer(_ana, room.RoundId, room.CurrentWord!.Readings[0]));

        // Ben no llegó a entrar: pierde el sitio, pero consta en el resultado.
        while (room.State != RoomState.Finished)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            room.Tick();
        }

        Assert.Equal([1, 2], ((GameEnded)room.Events[^1]).Standings.Select(s => s.Rank));
        Assert.Equal(RoomError.NotHost, room.Rematch(_ana));
        Assert.Equal(RoomError.NotHost, room.Rematch(Guid.NewGuid()));
    }
}
