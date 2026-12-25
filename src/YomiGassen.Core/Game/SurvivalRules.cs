using YomiGassen.Core.Words;

namespace YomiGassen.Core.Game;

/// <summary>Supervivencia: quien no acierta pierde una vida, y cada ronda es más difícil y más corta.</summary>
public static class SurvivalRules
{
    public const int Lives = 3;

    /// <summary>Límite por si nadie falla.</summary>
    public const int MaxRounds = 30;

    private const int RoundsPerLevel = 2;
    private static readonly TimeSpan ShorterEachRound = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan ShortestRound = TimeSpan.FromSeconds(5);

    public static int LevelOf(int roundNumber) => Math.Min(Word.MaxLevel, Word.MinLevel + ((roundNumber - 1) / RoundsPerLevel));

    public static TimeSpan RoundTime(TimeSpan first, int roundNumber)
    {
        var time = first - (ShorterEachRound * (roundNumber - 1));
        return time > ShortestRound ? time : ShortestRound;
    }
}
