using YomiGassen.Core.Answers;
using YomiGassen.Core.Words;

namespace YomiGassen.Core.Bots;

public enum BotDifficulty
{
    Beginner,
    Medium,
    Expert,
}

/// <param name="After">Tiempo desde el inicio de la ronda.</param>
public sealed record PlannedAnswer(TimeSpan After, string Answer);

/// <summary>
/// Decide qué responde un bot en una ronda. Es una función pura de la semilla, el bot y la ronda, de modo
/// que una partida con bots se puede repetir exactamente.
/// </summary>
public static class BotBrain
{
    /// <summary>Los tiempos de la tabla están pensados para rondas de esta duración; en las más cortas se encogen.</summary>
    private const double ReferenceRoundSeconds = 10;

    private sealed record Profile(double BaseChance, double ChancePerLevel, double MinSeconds, double MaxSeconds, int MaxMisses);

    private static Profile ProfileOf(BotDifficulty difficulty) => difficulty switch
    {
        BotDifficulty.Beginner => new(0.45, 0.05, 5, 9, 2),
        BotDifficulty.Medium => new(0.70, 0.04, 3, 6, 1),
        BotDifficulty.Expert => new(0.92, 0.02, 1.5, 3.5, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };

    public static double KnowChance(BotDifficulty difficulty, int level)
    {
        var profile = ProfileOf(difficulty);
        return Math.Clamp(profile.BaseChance - (profile.ChancePerLevel * level), 0, 1);
    }

    /// <returns>Respuestas en orden: los fallos y después el acierto. Vacío si no sabe la palabra.</returns>
    public static IReadOnlyList<PlannedAnswer> Plan(
        ulong seed, int botIndex, int roundNumber, BotDifficulty difficulty, Word word, TimeSpan roundTime)
    {
        var profile = ProfileOf(difficulty);
        var random = new SplitMix64(seed, botIndex, roundNumber);

        if (random.NextDouble() >= KnowChance(difficulty, word.Level))
        {
            return [];
        }

        var scale = Math.Min(1, roundTime.TotalSeconds / ReferenceRoundSeconds);
        var solveAt = TimeSpan.FromSeconds(LogNormalBetween(ref random, profile.MinSeconds, profile.MaxSeconds) * scale);
        var misses = (int)(random.NextDouble() * (profile.MaxMisses + 1));

        var answers = new List<PlannedAnswer>(misses + 1);
        for (var i = 1; i <= misses; i++)
        {
            answers.Add(new(solveAt * i / (misses + 1), WrongAnswerFor(word)));
        }

        answers.Add(new(solveAt, word.Readings[0]));
        return answers;
    }

    /// <summary>Log-normal centrada en la media geométrica; el 95 % cae dentro de los límites y el resto se recorta.</summary>
    private static double LogNormalBetween(ref SplitMix64 random, double min, double max)
    {
        var mean = Math.Log(min * max) / 2;
        var deviation = Math.Log(max / min) / 4;
        var normal = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        return Math.Clamp(Math.Exp(mean + (deviation * normal)), min, max);
    }

    private static string WrongAnswerFor(Word word)
    {
        // Como quien se deja la última sílaba; si por casualidad fuera otra lectura válida, algo que nunca lo es.
        var truncated = word.Readings[0][..^1];
        return truncated.Length > 0 && !AnswerValidator.IsCorrect(word, truncated) ? truncated : "？";
    }
}
