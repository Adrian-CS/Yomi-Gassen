using System.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using YomiGassen.Core.Answers;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Core.Tests;

public class BotTests
{
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(BotDifficulty.Beginner, 5, 9, 2)]
    [InlineData(BotDifficulty.Medium, 3, 6, 1)]
    [InlineData(BotDifficulty.Expert, 1.5, 3.5, 0)]
    public void Matches_the_difficulty_table(BotDifficulty difficulty, double min, double max, int maxMisses)
    {
        const int Rounds = 20_000;
        var word = TestData.Amateur;
        var plans = Enumerable.Range(1, Rounds)
            .Select(r => BotBrain.Plan(7, 0, r, difficulty, word, Round))
            .Where(p => p.Count > 0)
            .ToList();

        Assert.Equal(BotBrain.KnowChance(difficulty, word.Level), plans.Count / (double)Rounds, 0.015);
        Assert.All(plans, p =>
        {
            Assert.InRange(p[^1].After.TotalSeconds, min, max);
            Assert.True(AnswerValidator.IsCorrect(word, p[^1].Answer));
            Assert.All(p.SkipLast(1), miss => Assert.False(AnswerValidator.IsCorrect(word, miss.Answer)));
        });
        Assert.Equal(Enumerable.Range(1, maxMisses + 1), plans.Select(p => p.Count).Distinct().Order());
    }

    [Fact]
    public void Fits_short_rounds()
    {
        var round = TimeSpan.FromSeconds(5);
        var plans = Enumerable.Range(1, 1000)
            .Select(r => BotBrain.Plan(7, 0, r, BotDifficulty.Beginner, TestData.Amateur, round));
        Assert.All(plans.Where(p => p.Count > 0), p => Assert.True(p[^1].After < round));
    }

    [Fact]
    public void Full_match_against_three_bots_runs_in_under_a_second()
    {
        var clock = Stopwatch.StartNew();
        var room = PlayMatch(seed: 42);
        clock.Stop();

        Assert.Equal(RoomState.Finished, room.State);
        Assert.Equal(10, room.Events.OfType<RoundEnded>().Count());
        Assert.Equal(4, room.GetStandings().Count);
        Assert.Contains(room.Events.OfType<PlayerSolved>(), e => room.Players.Single(p => p.Id == e.PlayerId).IsBot);
        Assert.Equal(room.Players.Sum(p => p.Score), room.Events.OfType<PlayerSolved>().Sum(e => e.Points));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"Tardó {clock.Elapsed}");
    }

    [Fact]
    public void Same_seed_gives_the_same_match()
    {
        static string Log(ulong seed) => string.Join('\n', PlayMatch(seed).Events
            .Select(e => e switch
            {
                AnswerSubmitted a => $"{a.At} {a.PlayerId} {a.Answer} {a.Correct}",
                PlayerSolved s => $"{s.At} {s.PlayerId} {s.Order} {s.Points}",
                _ => $"{e.At} {e.GetType().Name}",
            }));

        Assert.Equal(Log(42), Log(42));
        Assert.NotEqual(Log(42), Log(43));
    }

    /// <summary>Un humano que siempre acierta a los 4 segundos contra un bot de cada nivel.</summary>
    private static Room PlayMatch(ulong seed)
    {
        var time = new FakeTimeProvider();
        var human = new Guid(1, 0, 0, new byte[8]);
        var room = new Room(time, human, "Ana");
        foreach (var difficulty in Enum.GetValues<BotDifficulty>())
        {
            room.AddBot(human, new Guid(2 + (int)difficulty, 0, 0, new byte[8]), $"Bot {difficulty}", difficulty);
        }

        Assert.Equal(RoomError.None, room.Start(human, TestData.Words(room.Settings.Rounds)));
        var session = new GameSession(room, time, seed);
        var answeredRound = 0;
        while (room.State != RoomState.Finished)
        {
            var next = session.NextDue!.Value;
            var humanAt = room.RoundStartedAt + TimeSpan.FromSeconds(4);
            var humanTurn = room.State == RoomState.Round && answeredRound != room.RoundId && humanAt <= next;
            time.SetUtcNow(humanTurn ? humanAt : next);
            if (humanTurn)
            {
                answeredRound = room.RoundId;
                Assert.Equal(AnswerOutcome.Correct, room.SubmitAnswer(human, room.RoundId, room.CurrentWord!.Readings[0]));
            }

            session.Advance();
        }

        return room;
    }
}
