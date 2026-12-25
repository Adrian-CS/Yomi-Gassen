using Microsoft.Extensions.Time.Testing;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Core.Tests;

public class RoomTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly Guid _host = Guid.NewGuid();
    private readonly Guid _guest = Guid.NewGuid();
    private readonly Room _room;

    public RoomTests()
    {
        _room = new Room(_time, _host, "Ana", new RoomSettings { Rounds = 5 });
        Assert.Equal(RoomError.None, _room.Join(_guest, "Ben"));
    }

    private string Reading => _room.CurrentWord!.Readings[0];

    private void Wait(double seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        _room.Tick();
    }

    private void StartFirstRound(int level = 1)
    {
        _room.SetReady(_guest, true);
        Assert.Equal(RoomError.None, _room.Start(_host, TestData.Words(5, level)));
        Wait(3);
        Assert.Equal(RoomState.Round, _room.State);
    }

    private void PlayToTheEnd()
    {
        while (_room.State != RoomState.Finished)
        {
            Wait(1);
        }
    }

    [Fact]
    public void Walks_through_every_state()
    {
        _room.SetReady(_guest, true);
        _room.Start(_host, TestData.Words(5));
        Assert.Equal(RoomState.Countdown, _room.State);
        Wait(2.9);
        Assert.Equal(RoomState.Countdown, _room.State);

        for (var round = 1; round <= 5; round++)
        {
            Wait(round == 1 ? 0.1 : 5);
            Assert.Equal((RoomState.Round, round), (_room.State, _room.RoundNumber));
            Wait(10);
            Assert.Equal(RoomState.RoundEnd, _room.State);
        }

        Wait(5);
        Assert.Equal(RoomState.Finished, _room.State);
        Assert.IsType<GameEnded>(_room.Events[^1]);
    }

    [Fact]
    public void Only_the_host_starts_and_only_when_everyone_is_ready()
    {
        Assert.Equal(RoomError.NotHost, _room.Start(_guest, TestData.Words(5)));
        Assert.Equal(RoomError.PlayersNotReady, _room.Start(_host, TestData.Words(5)));
        _room.SetReady(_guest, true);
        Assert.Equal(RoomError.InvalidWords, _room.Start(_host, TestData.Words(4)));
        Assert.Equal(RoomError.None, _room.Start(_host, TestData.Words(5)));
    }

    [Fact]
    public void Rejects_messages_that_do_not_fit_the_state()
    {
        StartFirstRound();
        Assert.Equal(RoomError.WrongState, _room.Join(Guid.NewGuid(), "Eva"));
        Assert.Equal(RoomError.WrongState, _room.Leave(_guest));
        Assert.Equal(RoomError.WrongState, _room.SetReady(_guest, false));
        Assert.Equal(RoomError.WrongState, _room.UpdateSettings(_host, new RoomSettings()));
        Assert.Equal(RoomError.WrongState, _room.AddBot(_host, Guid.NewGuid(), "Bot", BotDifficulty.Medium));
        Assert.Equal(RoomError.WrongState, _room.Rematch(_host));
    }

    [Fact]
    public void Limits_players_names_and_settings()
    {
        Assert.Equal(RoomError.AlreadyJoined, _room.Join(_guest, "Ben"));
        Assert.Equal(RoomError.InvalidName, _room.Join(Guid.NewGuid(), "  "));
        Assert.Equal(RoomError.InvalidName, _room.Join(Guid.NewGuid(), new string('a', 21)));
        Assert.Equal(RoomError.InvalidSettings, _room.UpdateSettings(_host, new RoomSettings { Rounds = 4 }));
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(RoomError.None, _room.AddBot(_host, Guid.NewGuid(), $"Bot {i}", BotDifficulty.Medium));
        }

        Assert.Equal(RoomError.RoomFull, _room.Join(Guid.NewGuid(), "Eva"));
    }

    [Fact]
    public void Scores_by_speed_and_order_and_ends_the_round_early()
    {
        StartFirstRound();
        Wait(2);
        Assert.Equal(AnswerOutcome.Wrong, _room.SubmitAnswer(_guest, _room.RoundId, "ちがう"));
        Assert.Equal(AnswerOutcome.Correct, _room.SubmitAnswer(_guest, _room.RoundId, Reading));
        Assert.Equal(AnswerOutcome.AlreadySolved, _room.SubmitAnswer(_guest, _room.RoundId, Reading));
        Wait(3);
        Assert.Equal(AnswerOutcome.Correct, _room.SubmitAnswer(_host, _room.RoundId, Reading));

        Assert.Equal(RoomState.RoundEnd, _room.State);
        Assert.Equal([("Ben", 210, 1), ("Ana", 170, 2)], _room.GetStandings().Select(s => (s.DisplayName, s.Score, s.Rank)));
    }

    [Fact]
    public void Rejects_answers_from_other_rounds_strangers_or_too_late()
    {
        StartFirstRound();
        var (round, reading) = (_room.RoundId, Reading);
        Assert.Equal(AnswerOutcome.Rejected, _room.SubmitAnswer(_host, round + 1, reading));
        Assert.Equal(AnswerOutcome.Rejected, _room.SubmitAnswer(Guid.NewGuid(), round, reading));

        // Llega justo al límite, antes de que nadie haya llamado a Tick.
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(AnswerOutcome.Rejected, _room.SubmitAnswer(_host, round, reading));
        Assert.Equal(RoomState.RoundEnd, _room.State);
    }

    [Fact]
    public void Public_events_never_reveal_the_reading_before_the_round_ends()
    {
        StartFirstRound();
        var reading = Reading;
        _room.SubmitAnswer(_guest, _room.RoundId, reading);

        var sent = _room.Events.Where(e => e.IsPublic)
            .Select(e => System.Text.Json.JsonSerializer.Serialize(e, e.GetType(), Relaxed)).ToList();
        Assert.NotEmpty(sent);
        Assert.DoesNotContain(sent, json => json.Contains(reading, StringComparison.Ordinal));

        Wait(10);
        Assert.Contains(reading, Assert.IsType<RoundEnded>(_room.Events[^1]).Readings);
    }

    private static readonly System.Text.Json.JsonSerializerOptions Relaxed =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public void Late_tick_keeps_the_original_schedule()
    {
        _room.SetReady(_guest, true);
        _room.Start(_host, TestData.Words(5));
        Wait(3 + 10 + 5 + 1);
        Assert.Equal((RoomState.Round, 2), (_room.State, _room.RoundNumber));
        Assert.Equal([0, 3, 13, 18], _room.Events.Select(e => (int)e.At.TotalSeconds));
    }

    [Fact]
    public void Keeps_the_seat_for_thirty_seconds()
    {
        StartFirstRound();
        _room.Disconnect(_guest);
        Wait(29);
        Assert.Equal(RoomError.None, _room.Reconnect(_guest));
        _room.Disconnect(_guest);
        Wait(30);
        Assert.Equal(RoomError.UnknownPlayer, _room.Reconnect(_guest));

        PlayToTheEnd();
        Assert.DoesNotContain(_room.Players, p => p.Id == _guest);
        Assert.Contains(Assert.IsType<GameEnded>(_room.Events[^1]).Standings, s => s.PlayerId == _guest);
    }

    [Fact]
    public void Does_not_wait_for_disconnected_players()
    {
        StartFirstRound();
        _room.SubmitAnswer(_host, _room.RoundId, Reading);
        Assert.Equal(RoomState.Round, _room.State);
        _room.Disconnect(_guest);
        Assert.Equal(RoomState.RoundEnd, _room.State);
    }

    [Fact]
    public void Passes_the_host_role_on_and_closes_without_humans()
    {
        _room.AddBot(_host, Guid.NewGuid(), "Bot", BotDifficulty.Expert);
        _room.Leave(_host);
        Assert.Equal(_guest, _room.HostId);
        _room.Leave(_guest);
        Assert.Equal(RoomState.Closed, _room.State);
        Assert.Null(_room.NextDeadline);
    }

    [Fact]
    public void Closes_when_abandoned_mid_match()
    {
        StartFirstRound();
        _room.Disconnect(_host);
        _room.Disconnect(_guest);
        Wait(300);
        Assert.Equal(RoomState.Closed, _room.State);
        Assert.IsType<GameEnded>(_room.Events[^1]);
    }

    [Fact]
    public void Closes_after_ten_idle_minutes()
    {
        Wait(599);
        Assert.Equal(RoomState.Waiting, _room.State);
        _room.SetReady(_guest, true);
        Wait(599);
        Assert.Equal(RoomState.Waiting, _room.State);
        Wait(1);
        Assert.Equal(RoomState.Closed, _room.State);
    }

    [Fact]
    public void Rematch_resets_scores_but_not_round_ids()
    {
        StartFirstRound();
        var first = _room.RoundId;
        _room.SubmitAnswer(_host, first, Reading);
        PlayToTheEnd();
        Assert.Equal(RoomError.NotHost, _room.Rematch(_guest));
        Assert.Equal(RoomError.None, _room.Rematch(_host));
        Assert.All(_room.Players, p => Assert.Equal((0, false), (p.Score, p.IsReady)));

        StartFirstRound();
        Assert.Equal(1, _room.RoundNumber);
        Assert.True(_room.RoundId > first);
        Assert.Equal(1, _room.Events[0].Seq);
    }

    [Fact]
    public void Ties_share_rank()
    {
        StartFirstRound();
        PlayToTheEnd();
        Assert.All(_room.GetStandings(), s => Assert.Equal(1, s.Rank));
    }
}
