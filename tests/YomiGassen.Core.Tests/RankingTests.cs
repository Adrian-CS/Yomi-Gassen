using FsCheck.Xunit;
using YomiGassen.Core.Ranking;

namespace YomiGassen.Core.Tests;

public class RankingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Ejemplo resuelto del artículo de Glickman.</summary>
    [Fact]
    public void Matches_the_worked_example_of_the_paper()
    {
        var updated = Glicko2.Update(new(1500, 200, 0.06),
        [
            new(new(1400, 30, 0.06), 1),
            new(new(1550, 100, 0.06), 0),
            new(new(1700, 300, 0.06), 0),
        ]);
        Assert.Equal(1464.06, updated.Value, 0.01);
        Assert.Equal(151.52, updated.Deviation, 0.01);
        Assert.Equal(0.05999, updated.Volatility, 0.00001);
    }

    [Fact]
    public void Not_playing_only_raises_uncertainty()
    {
        var updated = Glicko2.Update(new(1500, 200, 0.06), []);
        Assert.Equal((1500, 0.06), (updated.Value, updated.Volatility));
        Assert.Equal(200.27, updated.Deviation, 0.01);
    }

    [Fact]
    public void A_match_rewards_the_order_and_treats_ties_alike()
    {
        var ratings = Glicko2.UpdateMatch([(Rating.Initial, 1), (Rating.Initial, 2), (Rating.Initial, 2), (Rating.Initial, 4)]);
        Assert.True(ratings[0].Value > ratings[1].Value);
        Assert.Equal(ratings[1], ratings[2]);
        Assert.Equal(1500, ratings[1].Value, 0.001);
        Assert.True(ratings[3].Value < 1500);
        Assert.All(ratings, r => Assert.True(r.Deviation < Rating.MaxDeviation));
    }

    [Property]
    public bool Stays_finite_and_winning_never_hurts(ushort rating, ushort rival, byte deviation, byte rivalDeviation)
    {
        var player = new Rating(rating % 3000, 30 + deviation, 0.06);
        var opponent = new Rating(rival % 3000, 30 + rivalDeviation, 0.06);
        var won = Glicko2.Update(player, [new(opponent, 1)]);
        var lost = Glicko2.Update(player, [new(opponent, 0)]);
        return won.Value >= player.Value && lost.Value <= player.Value
            && double.IsFinite(won.Volatility) && won.Deviation is > 0 and <= Rating.MaxDeviation;
    }

    [Fact]
    public void A_new_season_keeps_the_rating_but_not_the_certainty()
    {
        var veteran = new Rating(1800, 50, 0.06);
        Assert.Equal(new Rating(1800, 125, 0.06), veteran.CarryOver(1));
        Assert.Equal(veteran, veteran.CarryOver(0));
        Assert.InRange(veteran.CarryOver(20).Deviation, 345, 350);
    }

    [Theory]
    [InlineData("2026-12-31T23:59:59Z", "2026-4")]
    [InlineData("2027-01-01T00:00:00Z", "2027-1")]
    [InlineData("2027-01-01T00:30:00+01:00", "2026-4")]
    public void Seasons_are_calendar_quarters_in_utc(string instant, string name)
    {
        var season = Season.At(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(name, season.Name);
        Assert.Equal(season.EndsAt, new Season(season.Id + 1).StartsAt);
    }

    private static QueuedPlayer Waiting(double rating, double seconds) => new(Guid.NewGuid(), rating, Now.AddSeconds(-seconds));

    [Fact]
    public void Four_similar_players_start_at_once()
    {
        var group = Assert.Single(Matchmaker.FindGroups([Waiting(1500, 1), Waiting(1550, 0), Waiting(1450, 0), Waiting(1600, 0)], Now));
        Assert.Equal(4, group.Count);
    }

    [Fact]
    public void Two_players_start_after_a_while()
    {
        Assert.Empty(Matchmaker.FindGroups([Waiting(1500, 9), Waiting(1500, 0)], Now));
        Assert.Single(Matchmaker.FindGroups([Waiting(1500, 10), Waiting(1500, 0)], Now));
    }

    [Fact]
    public void Tolerance_grows_with_the_wait()
    {
        Assert.Empty(Matchmaker.FindGroups([Waiting(1500, 12), Waiting(2000, 0)], Now));
        Assert.Single(Matchmaker.FindGroups([Waiting(1500, 15), Waiting(2000, 0)], Now));
    }

    [Fact]
    public void Splits_large_queues_and_uses_nobody_twice()
    {
        var queue = Enumerable.Range(0, 21).Select(i => Waiting(1500 + (i % 3 * 1000), 5)).ToList();
        var groups = Matchmaker.FindGroups(queue, Now);
        Assert.Equal([7, 7, 7], groups.Select(g => g.Count));
        Assert.Equal(21, groups.SelectMany(g => g).Distinct().Count());
        Assert.All(groups, g => Assert.Single(g.Select(p => p.Rating).Distinct()));
    }
}
