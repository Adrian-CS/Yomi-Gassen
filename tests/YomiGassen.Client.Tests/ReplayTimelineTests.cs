using YomiGassen.Client.Game;
using YomiGassen.Contracts;

namespace YomiGassen.Client.Tests;

public class ReplayTimelineTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly ReplayTimeline Timeline = new(new(
        Guid.NewGuid(), "survival", "general", 0, 25_000,
        [new(Ana, "Ana", false, 1), new(Ben, "Ben", false, 2)],
        [
            new(1, "素人", 3, 3000, 8000, 10_000, ["しろうと"], "amateur",
                [new(4000, Ana, "そじん", null), new(5000, Ben, "しろうと", 180), new(8000, Ana, "しろうと", 150)], []),
            new(2, "市場", 1, 13_000, 20_000, 10_000, ["いちば"], "market", [new(15_000, Ana, "いちば", 200)], [Ben]),
        ]));

    [Fact]
    public void Starts_with_the_countdown()
    {
        var frame = Timeline.At(0);
        Assert.Null(frame.Round);
        Assert.All(frame.Seats, s => Assert.Equal((0, 3), (s.Score, s.Lives)));
    }

    [Fact]
    public void Shows_each_attempt_as_it_happened()
    {
        var frame = Timeline.At(4500);
        Assert.Equal((1, false, 0.85), (frame.Round!.Number, frame.IsRevealed, Math.Round(frame.TimeLeft, 2)));
        var ana = frame.Seats.Single(s => s.Player.Id == Ana);
        Assert.Equal(("そじん", null, 0), (ana.Answer, ana.Gain, ana.Score));

        frame = Timeline.At(8000);
        Assert.True(frame.IsRevealed);
        Assert.Equal([(Ben, 180), (Ana, 150)], frame.Seats.Select(s => (s.Player.Id, s.Score)));
    }

    [Fact]
    public void Lives_go_down_when_the_round_ends_and_come_back_when_rewinding()
    {
        Assert.Equal(3, Timeline.At(19_999).Seats.Single(s => s.Player.Id == Ben).Lives);
        Assert.Equal(2, Timeline.At(20_000).Seats.Single(s => s.Player.Id == Ben).Lives);
        Assert.Null(Timeline.At(13_000).Seats[0].Answer);
        Assert.Equal(3, Timeline.At(9000).Seats.Single(s => s.Player.Id == Ben).Lives);
    }

    [Fact]
    public void Jumps_between_rounds()
    {
        Assert.Equal([3000, 13_000, 25_000], new[] { 0, 3000, 13_000 }.Select(Timeline.NextRound));
        Assert.Equal([0, 3000, 3000, 13_000], new[] { 3500, 9000, 13_500, 18_000 }.Select(Timeline.PreviousRound));
    }
}
