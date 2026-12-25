using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Core.Ranking;
using YomiGassen.Infrastructure;

namespace YomiGassen.Integration.Tests;

public class RankingQueriesTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Season Autumn = Season.At(Start);
    private readonly Guid _ana = Guid.NewGuid();
    private readonly Guid _ben = Guid.NewGuid();
    private readonly Guid _eva = Guid.NewGuid();
    private readonly YomiDbContext _db = YomiDbContext.Create(postgres.ConnectionString($"ranking_{Guid.NewGuid():N}"));

    public Task InitializeAsync() => _db.Database.MigrateAsync();

    public async Task DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync();
        await _db.DisposeAsync();
    }

    /// <param name="order">Del primero al último.</param>
    private async Task<(MatchRow Match, IReadOnlyList<Contracts.RatingChange> Changes)> PlayAsync(
        DateTimeOffset at, bool ranked, params Guid[] order)
    {
        var match = new MatchRow
        {
            Id = Guid.NewGuid(),
            Mode = ranked ? "ranked" : "race",
            Settings = "{}",
            StartedAt = at.AddMinutes(-2),
            EndedAt = at,
            Players = [.. order.Select((id, i) => new MatchPlayerRow { PlayerId = id, FinalRank = (short)(i + 1), Score = 100 - i })],
            Events = [new()
            {
                Seq = 1,
                Type = "round_ended",
                Payload = JsonSerializer.Serialize(new
                {
                    wordId = 7, surface = "素人", readings = new[] { "しろうと" }, meaningEn = "amateur", missed = order[1..],
                }),
            }],
        };
        var changes = await SaveAsync(match, ranked);
        return (match, changes);
    }

    private async Task<IReadOnlyList<Contracts.RatingChange>> SaveAsync(MatchRow match, bool ranked)
    {
        _db.ChangeTracker.Clear();
        return await MatchStore.SaveAsync(_db, match, match.Players.Select(p => new PlayerRow
        {
            Id = p.PlayerId,
            DisplayName = p.PlayerId == _ana ? "Ana" : p.PlayerId == _ben ? "Ben" : p.PlayerId == _eva ? "Eva" : "Otro",
        }), ranked);
    }

    [Fact]
    public async Task Saving_twice_rates_once()
    {
        var (match, changes) = await PlayAsync(Start, true, _ana, _ben);
        Assert.Equal(changes.OrderBy(c => c.PlayerId), (await SaveAsync(match, true)).OrderBy(c => c.PlayerId));
        Assert.All(await _db.Ratings.AsNoTracking().ToListAsync(), r => Assert.Equal(1, r.Games));

        // La puntuación guardada es la que da Glicko-2, sin perder precisión por el camino.
        var expected = Glicko2.UpdateMatch([(Rating.Initial, 1), (Rating.Initial, 2)])[0];
        Assert.Equal(expected, await MatchStore.CurrentRatingAsync(_db, _ana, Autumn));
    }

    [Fact]
    public async Task A_new_season_starts_from_the_last_rating()
    {
        await PlayAsync(Start, true, _ana, _ben);
        var autumn = await MatchStore.CurrentRatingAsync(_db, _ana, Autumn);
        var winter = new Season(Autumn.Id + 1);
        Assert.Equal(autumn.CarryOver(1), await MatchStore.CurrentRatingAsync(_db, _ana, winter));

        await PlayAsync(winter.StartsAt.AddDays(1), true, _ana, _ben);
        await RankingQueries.RefreshLeaderboardAsync(_db);
        var past = Assert.Single((await RankingQueries.SeasonAsync(_db, Autumn.Id, 0, 10)).Rows, r => r.PlayerId == _ana);
        Assert.Equal((int)Math.Round(autumn.Visible), past.Points);
        Assert.Equal(2, (await RankingQueries.SeasonAsync(_db, winter.Id, 0, 10)).Rows.Count);
        Assert.Equal(2, await _db.Seasons.CountAsync());
    }

    [Fact]
    public async Task Leaderboard_pages_share_position_on_ties_and_skip_nobody()
    {
        // Diez parejas con el mismo resultado: diez empatados arriba y diez abajo.
        for (var i = 0; i < 10; i++)
        {
            await PlayAsync(Start, true, Guid.NewGuid(), Guid.NewGuid());
        }

        await RankingQueries.RefreshLeaderboardAsync(_db);
        var first = await RankingQueries.SeasonAsync(_db, Autumn.Id, 0, 15);
        var second = await RankingQueries.SeasonAsync(_db, Autumn.Id, first.Next!.Value, 15);
        Assert.Null(second.Next);
        var rows = first.Rows.Concat(second.Rows).ToList();
        Assert.Equal(20, rows.DistinctBy(r => r.PlayerId).Count());
        Assert.Equal([.. Enumerable.Repeat(1, 10), .. Enumerable.Repeat(11, 10)], rows.Select(r => r.Position));
    }

    [Fact]
    public async Task Weekly_and_friends_tables_count_only_what_they_should()
    {
        await PlayAsync(Start.AddDays(-7), true, _ana, _eva);
        var (_, changes) = await PlayAsync(Start, true, _ben, _ana);
        await PlayAsync(Start, true, Guid.NewGuid(), Guid.NewGuid());

        var week = (await RankingQueries.SinceAsync(_db, Server.RankingEndpoints.WeekStart(Start), 10)).Rows;
        Assert.Equal(4, week.Count);
        var ben = changes.Single(c => c.PlayerId == _ben);
        Assert.InRange(week.Single(r => r.PlayerId == _ben).Points, ben.After - ben.Before - 1, ben.After - ben.Before + 1);
        Assert.Equal(1, week.Single(r => r.PlayerId == _ana).Games);

        var friends = (await RankingQueries.FriendsAsync(_db, _ben, Autumn.Id, 10)).Rows;
        Assert.Equal(new[] { _ana, _ben }.Order(), friends.Select(r => r.PlayerId).Order());
    }

    [Theory]
    [InlineData("2026-12-25T10:00:00Z", "2026-12-21")]
    [InlineData("2026-12-27T23:59:59Z", "2026-12-21")]
    [InlineData("2026-12-28T00:00:00Z", "2026-12-28")]
    public void Weeks_start_on_monday(string now, string monday) => Assert.Equal(
        monday,
        Server.RankingEndpoints.WeekStart(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture)).ToString("yyyy-MM-dd"));

    [Fact]
    public async Task Profile_counts_streaks_and_history_is_paged()
    {
        var won = new[] { true, true, true, false, true, true };
        var ids = new List<Guid>();
        for (var i = 0; i < won.Length; i++)
        {
            // La primera no es clasificatoria. Las dos últimas acaban en el mismo instante.
            var (match, _) = await PlayAsync(Start.AddHours(Math.Min(i, 4)), i > 0, won[i] ? [_ana, _ben] : [_ben, _ana]);
            ids.Add(match.Id);
        }

        await RankingQueries.RefreshLeaderboardAsync(_db);
        var profile = await RankingQueries.ProfileAsync(_db, _ana, Autumn.Id);
        Assert.Equal(("Ana", 1, 6, 5, 3), (profile!.Name, profile.Position, profile.Matches, profile.Wins, profile.BestStreak));
        Assert.Equal(2, profile.CurrentStreak);
        Assert.Equal(0, (await RankingQueries.ProfileAsync(_db, _ben, Autumn.Id))!.CurrentStreak);
        Assert.Null(await RankingQueries.ProfileAsync(_db, Guid.NewGuid(), Autumn.Id));

        var newest = await RankingQueries.MatchesAsync(_db, _ana, null, 4);
        var oldest = await RankingQueries.MatchesAsync(_db, _ana, newest[^1].Id, 4);
        Assert.Equal(2, oldest.Count);
        Assert.Equal(ids.Order(), newest.Concat(oldest).Select(m => m.Id).Order());
        Assert.Equal(("race", null), (oldest[^1].Mode, oldest[^1].Change));
        Assert.Equal(["Ben", "Ana"], newest.Concat(oldest).Single(m => m.Rank == 2).Players);

        var history = await RankingQueries.RatingHistoryAsync(_db, _ana, 100);
        Assert.Equal(5, history.Count);
        Assert.Equal(profile.Points, history.Max(p => p.Points)); // las dos últimas, simultáneas, son victorias
        Assert.Equal(history[^1].Points - 800, history.Sum(p => p.Change));

        var missed = Assert.Single(await RankingQueries.MissedWordsAsync(_db, _ana, 10));
        Assert.Equal(("素人", "しろうと", 1, 6), (missed.Surface, missed.Readings.Single(), missed.Missed, missed.Seen));
    }
}
