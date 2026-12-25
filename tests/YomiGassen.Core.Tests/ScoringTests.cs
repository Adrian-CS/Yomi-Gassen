using FsCheck.Xunit;
using YomiGassen.Core.Game;

namespace YomiGassen.Core.Tests;

public class ScoringTests
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(0, 1, false, 230)]
    [InlineData(2.5, 1, false, 205)]
    [InlineData(2.5, 2, false, 195)]
    [InlineData(2.5, 3, false, 185)]
    [InlineData(2.5, 4, false, 175)]
    [InlineData(3.333, 4, false, 166)]
    [InlineData(10, 8, false, 100)]
    [InlineData(0, 1, true, 345)]
    [InlineData(2.5, 1, true, 307)]
    public void Follows_the_formula(double seconds, int order, bool hard, int expected) =>
        Assert.Equal(expected, Scoring.RoundPoints(TimeSpan.FromSeconds(seconds), Round, order, hard));

    [Property]
    public bool Stays_in_range_and_never_rewards_being_slower(int a, int b, FsCheck.PositiveInt order, bool hard)
    {
        int Points(int ms) => Scoring.RoundPoints(TimeSpan.FromMilliseconds(ms), Round, order.Get, hard);
        return Points(Math.Min(a, b)) >= Points(Math.Max(a, b)) && Points(a) is >= 100 and <= 345;
    }
}
