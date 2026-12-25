using System.Net;
using System.Net.Http.Json;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;
using YomiGassen.Infrastructure;

namespace YomiGassen.Integration.Tests;

public class CompetitionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private readonly GameServer _server = new(postgres, "competition");

    public Task InitializeAsync() => _server.InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)_server).DisposeAsync();

    [Fact]
    public async Task Quick_match_pairs_players_and_updates_their_ratings()
    {
        await using var ana = await _server.ConnectAsync("Ana");
        await using var ben = await _server.ConnectAsync("Ben");
        await using var eva = await _server.ConnectAsync("Eva");
        Assert.Equal(RoomError.InvalidName, await ana.CallAsync<RoomError>(nameof(IGameHub.QuickMatch), " "));
        Assert.Equal(RoomError.None, await eva.CallAsync<RoomError>(nameof(IGameHub.QuickMatch), "Eva"));
        await eva.CallAsync<object?>(nameof(IGameHub.CancelQuickMatch));
        ana.OnRound = r => ana.AnswerAsync(r, _server.Readings[r.Surface]);
        foreach (var player in new[] { ana, ben })
        {
            Assert.Equal(RoomError.None, await player.CallAsync<RoomError>(nameof(IGameHub.QuickMatch), player.Name));
        }

        var code = await ana.WaitForAsync<string>();
        Assert.Equal(code, await ben.WaitForAsync<string>());
        Assert.Equal(RoomError.WrongState, await eva.JoinAsync(code));
        Assert.Equal(RoomError.None, await ana.JoinAsync(code));
        Assert.Equal(RoomError.None, await ben.JoinAsync(code));
        var snapshot = await ana.WaitForAsync<RoomSnapshot>();
        Assert.True(snapshot.Room.IsRanked);

        var result = await ben.WaitForAsync<GameResult>(r => r.Ratings is not null);
        var won = result.Ratings!.Single(r => r.PlayerId == ana.Id);
        var lost = result.Ratings!.Single(r => r.PlayerId == ben.Id);
        Assert.Equal((800, 800), (won.Before, lost.Before));
        Assert.True(won.After > lost.After);

        await using var db = YomiDbContext.Create(_server.ConnectionString);
        await RankingQueries.RefreshLeaderboardAsync(db);
        using var api = _server.CreateApi(ben.Guest);
        var page = await api.GetFromJsonAsync<LeaderboardPage>(ApiRoutes.SeasonLeaderboard);
        Assert.Contains(page!.Rows, r => r.PlayerId == ana.Id && r.Points == won.After && r.Games == 1);
        var friends = await api.GetFromJsonAsync<LeaderboardPage>(ApiRoutes.FriendsLeaderboard);
        Assert.Equal([(1, ana.Id), (2, ben.Id)], friends!.Rows.Select(r => (r.Position, r.PlayerId)));
        var week = await api.GetFromJsonAsync<LeaderboardPage>(ApiRoutes.WeekLeaderboard);
        Assert.Contains(week!.Rows, r => r.PlayerId == ana.Id && r.Points == won.After - won.Before);
        var missed = await api.GetFromJsonAsync<MissedWord[]>($"{ApiRoutes.Players}/{ben.Id}/missed");
        Assert.Equal(10, missed!.Length);
        Assert.All(missed, w => Assert.Equal(_server.Readings[w.Surface], Assert.Single(w.Readings)));
        Assert.Empty((await api.GetFromJsonAsync<MissedWord[]>($"{ApiRoutes.Players}/{ana.Id}/missed"))!);
        Assert.Single((await api.GetFromJsonAsync<SeasonView[]>(ApiRoutes.Seasons))!);

        using var anonymous = _server.CreateApi();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ApiRoutes.FriendsLeaderboard)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"{ApiRoutes.Players}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task Survival_ends_when_one_player_is_left()
    {
        await using var ana = await _server.ConnectAsync("Ana");
        await using var ben = await _server.ConnectAsync("Ben");
        var code = await ana.CreateRoomAsync(new RoomSettings { Mode = GameMode.Survival, SecondsPerRound = 5 });
        await ben.JoinAsync(code);
        await ben.CallAsync<RoomError>(nameof(IGameHub.SetReady), true);
        ana.OnRound = async r =>
        {
            await ana.AnswerAsync(r, "<b>漢字</b>"); // no es una lectura: en la repetición no se ve
            await ana.AnswerAsync(r, _server.Readings[r.Surface]);
        };
        Assert.Equal(RoomError.None, await ana.CallAsync<RoomError>(nameof(IGameHub.StartGame)));

        var result = await ana.WaitForAsync<GameResult>();
        Assert.Equal([ana.Id, ben.Id], result.Standings.Select(s => s.PlayerId));
        Assert.Equal([1, 1, 2], ana.Received<RoundView>().Select(r => r.Level));
        Assert.Contains(ana.Received<RoomView>(), r => r.Players.Any(p => p.Id == ben.Id && p.Lives == 1));

        var match = await _server.WaitForMatchAsync(result.MatchId);
        Assert.Equal(("survival", null), (match.Mode, match.SeasonId));
        Assert.All(match.Players, p => Assert.Null(p.RatingAfter));

        using var api = _server.CreateApi();
        var replay = (await api.GetFromJsonAsync<ReplayView>($"{ApiRoutes.Matches}/{result.MatchId}/replay"))!;
        Assert.Equal(("survival", "general", 3), (replay.Mode, replay.Category, replay.Rounds.Count));
        Assert.Equal([(ana.Id, 1), (ben.Id, 2)], replay.Players.Select(p => (p.Id, p.Rank)));
        Assert.All(replay.Rounds, r =>
        {
            Assert.Equal([ben.Id], r.Missed);
            Assert.Equal(["…", _server.Readings[r.Surface]], r.Answers.Select(a => a.Text));
            Assert.Null(r.Answers[0].Points);
        });
        Assert.Equal(result.Standings[0].Score, replay.Rounds.Sum(r => r.Answers.Sum(a => a.Points ?? 0)));
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync($"{ApiRoutes.Matches}/{Guid.NewGuid()}/replay")).StatusCode);
    }
}
