using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;
using YomiGassen.Infrastructure;

namespace YomiGassen.Integration.Tests;

[Collection(PostgresCollection.Name)]
public class GameHubTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly RoomSettings Short = new() { Rounds = 5 };
    private readonly GameServer _server = new(postgres);

    public Task InitializeAsync() => _server.InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)_server).DisposeAsync();

    private static async Task<string> CreateRoomAsync(TestPlayer host, RoomSettings? settings = null)
    {
        var created = await host.CallAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), host.Name, settings ?? Short);
        Assert.Equal(RoomError.None, created.Error);
        return created.Code!;
    }

    [Fact]
    public async Task Four_players_finish_a_match_and_it_is_saved()
    {
        var players = await Task.WhenAll(new[] { "Ana", "Ben", "Chie", "Dai" }.Select(n => _server.ConnectAsync(n)));
        var host = players[0];
        var code = await CreateRoomAsync(host);
        foreach (var guest in players[1..])
        {
            Assert.Equal(RoomError.None, await guest.JoinAsync(code.ToLowerInvariant()));
            Assert.Equal(RoomError.None, await guest.CallAsync<RoomError>(nameof(IGameHub.SetReady), true));
        }

        // Ana y Ben aciertan, Chie falla antes de acertar y Dai no responde nunca.
        host.OnRound = r => host.AnswerAsync(r, _server.Readings[r.Surface]);
        players[1].OnRound = r => players[1].AnswerAsync(r, _server.Readings[r.Surface]);
        players[2].OnRound = async r =>
        {
            Assert.Equal(AnswerOutcome.Wrong, await players[2].AnswerAsync(r, "ちがう"));
            await players[2].AnswerAsync(r, _server.Readings[r.Surface]);
        };

        Assert.Equal(RoomError.NotHost, await players[1].CallAsync<RoomError>(nameof(IGameHub.StartGame)));
        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.StartGame)));

        var results = await Task.WhenAll(players.Select(p => p.WaitForAsync<GameResult>()));
        var result = results[0];
        Assert.All(results, r => Assert.Equal(result.MatchId, r.MatchId));
        Assert.Equal((players[3].Id, 0, 4), (result.Standings[3].PlayerId, result.Standings[3].Score, result.Standings[3].Rank));
        Assert.All(players, p =>
        {
            Assert.Equal([1, 2, 3, 4, 5], p.Received<RoundView>().Select(r => r.Number));
            Assert.Equal(5, p.Received<RoundResult>().Count());
            Assert.Equal(15, p.Received<SolveView>().Count());
        });

        await using var db = YomiDbContext.Create(_server.ConnectionString);
        var match = await WaitForMatchAsync(db, result.MatchId);
        Assert.Equal("race", match.Mode);
        Assert.InRange((match.EndedAt - match.StartedAt).TotalSeconds, 5 * 10, 5 * 16 + 5);
        Assert.Equal(
            result.Standings.Select(s => (s.PlayerId, s.Score, (short)s.Rank)).Order(),
            match.Players.Select(p => (p.PlayerId, p.Score, p.FinalRank)).Order());

        var events = match.Events.OrderBy(e => e.Seq).ToList();
        Assert.Equal(Enumerable.Range(1, events.Count), events.Select(e => e.Seq));
        Assert.Equal(5, events.Count(e => e.Type == "answer" && !JsonDocument.Parse(e.Payload).RootElement.GetProperty("correct").GetBoolean()));
        Assert.Equal(15, events.Count(e => e.Type == "solved"));
        var names = await db.Players.Where(p => players.Select(x => x.Id).Contains(p.Id)).Select(p => p.DisplayName).ToListAsync();
        Assert.Equal(["Ana", "Ben", "Chie", "Dai"], names.Order());

        foreach (var player in players)
        {
            await player.DisposeAsync();
        }
    }

    [Fact]
    public async Task Bots_play_a_match_and_a_rematch()
    {
        await using var host = await _server.ConnectAsync("Ana");
        await CreateRoomAsync(host);
        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.AddBot), BotDifficulty.Expert));
        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.AddBot), BotDifficulty.Expert));
        host.OnRound = r => host.AnswerAsync(r, _server.Readings[r.Surface]);

        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.StartGame)));
        var first = await host.WaitForAsync<GameResult>();
        Assert.Contains(host.Received<SolveView>(), s => s.PlayerId != host.Id);
        Assert.Equal(3, first.Standings.Count);

        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.Rematch)));
        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.StartGame)));
        var second = await host.WaitForAsync<GameResult>(r => r.MatchId != first.MatchId);

        await using var db = YomiDbContext.Create(_server.ConnectionString);
        var saved = await WaitForMatchAsync(db, second.MatchId);
        Assert.Equal(1, saved.Events.Min(e => e.Seq));
        Assert.Equal(5, saved.Events.Count(e => e.Type == "round_started"));
        Assert.Equal(2, await db.Players.CountAsync(p => p.IsBot));
    }

    [Fact]
    public async Task A_player_who_reconnects_recovers_the_seat_and_the_round()
    {
        await using var host = await _server.ConnectAsync("Ana");
        var guest = await _server.ConnectAsync("Ben");
        var code = await CreateRoomAsync(host, new RoomSettings { Rounds = 5, SecondsPerRound = 20 });
        await guest.JoinAsync(code);
        await guest.CallAsync<RoomError>(nameof(IGameHub.SetReady), true);
        await host.CallAsync<RoomError>(nameof(IGameHub.StartGame));
        var round = await guest.WaitForAsync<RoundView>();
        Assert.Equal(AnswerOutcome.Correct, await guest.AnswerAsync(round, _server.Readings[round.Surface]));

        await guest.DisposeAsync();
        await host.WaitForAsync<RoomView>(r => r.Players.Any(p => p.Id == guest.Id && !p.IsConnected));

        await using var back = await _server.ConnectAsync("Ben", guest.Guest);
        Assert.Equal(RoomError.None, await back.JoinAsync(code));
        var snapshot = await back.WaitForAsync<RoomSnapshot>();
        Assert.Equal(round, snapshot.Round);
        Assert.Equal(guest.Id, Assert.Single(snapshot.Solves).PlayerId);
        Assert.Null(snapshot.Result);
        Assert.All(snapshot.Room.Players, p => Assert.True(p.IsConnected));
        Assert.Equal(AnswerOutcome.AlreadySolved, await back.AnswerAsync(round, "x"));
    }

    [Fact]
    public async Task A_second_connection_replaces_the_first()
    {
        await using var first = await _server.ConnectAsync("Ana");
        var code = await CreateRoomAsync(first);
        await using var second = await _server.ConnectAsync("Ana", first.Guest);
        Assert.Equal(RoomError.None, await second.JoinAsync(code));
        await first.WaitForAsync<string>(m => m == nameof(IGameClient.Replaced));

        // Al cerrarse la conexión antigua, el jugador sigue dentro con la nueva.
        await first.DisposeAsync();
        Assert.Equal(RoomError.None, await second.CallAsync<RoomError>(nameof(IGameHub.AddBot), BotDifficulty.Medium));
        var room = await second.WaitForAsync<RoomView>(r => r.Players.Count == 2);
        Assert.True(room.Players[0].IsConnected);
    }

    [Fact]
    public async Task Limits_answers_per_second()
    {
        await using var host = await _server.ConnectAsync("Ana");
        await CreateRoomAsync(host, new RoomSettings { Rounds = 5, SecondsPerRound = 20 });
        await host.CallAsync<RoomError>(nameof(IGameHub.AddBot), BotDifficulty.Beginner);
        await host.CallAsync<RoomError>(nameof(IGameHub.StartGame));
        var round = await host.WaitForAsync<RoundView>();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => host.AnswerAsync(round, "ちがう")));
        Assert.Equal(AnswerOutcome.Wrong, outcomes[0]);
        Assert.Contains(AnswerOutcome.Rejected, outcomes);
    }

    [Fact]
    public async Task Rejects_bad_input_without_breaking_the_room()
    {
        await using var host = await _server.ConnectAsync("Ana");
        var invalid = await host.CallAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), " ", Short);
        Assert.Equal(new CreateRoomResult(RoomError.InvalidName, null), invalid);
        invalid = await host.CallAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), "Ana", null);
        Assert.Equal(RoomError.InvalidSettings, invalid.Error);
        Assert.Equal(RoomError.RoomNotFound, await host.JoinAsync("NOPE22"));
        Assert.Equal(RoomError.RoomNotFound, await host.CallAsync<RoomError>(nameof(IGameHub.StartGame)));

        await CreateRoomAsync(host, new RoomSettings { Rounds = 20, MinLevel = 1, MaxLevel = 1 });
        Assert.Equal(RoomError.InvalidSettings, await host.CallAsync<RoomError>(nameof(IGameHub.AddBot), 99));
        Assert.Equal(RoomError.InvalidSettings, await host.CallAsync<RoomError>(nameof(IGameHub.UpdateSettings), new object?[] { null }));
        Assert.Equal(RoomError.None, await host.CallAsync<RoomError>(nameof(IGameHub.AddBot), BotDifficulty.Medium));
        Assert.Equal(AnswerOutcome.Rejected, await host.CallAsync<AnswerOutcome>(nameof(IGameHub.SubmitAnswer), 1, null));

        // Solo hay 5 palabras de nivel 1.
        Assert.Equal(RoomError.InvalidWords, await host.CallAsync<RoomError>(nameof(IGameHub.StartGame)));
    }

    [Fact]
    public async Task Requires_a_valid_token()
    {
        var guest = new GuestSession(Guid.NewGuid(), "falso");
        await using var intruder = new TestPlayer("Eva", guest, new Uri(_server.BaseAddress, HubRoutes.Game));
        var error = await Assert.ThrowsAsync<HttpRequestException>(intruder.StartAsync);
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    private static async Task<MatchRow> WaitForMatchAsync(YomiDbContext db, Guid id)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await db.Matches.AsNoTracking().Include(m => m.Players).Include(m => m.Events)
                .SingleOrDefaultAsync(m => m.Id == id) is { } match)
            {
                return match;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("La partida no se ha guardado.");
    }
}
