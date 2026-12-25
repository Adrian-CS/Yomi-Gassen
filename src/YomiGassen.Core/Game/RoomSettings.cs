using YomiGassen.Core.Words;

namespace YomiGassen.Core.Game;

public enum GameMode
{
    Race,
    Survival,
}

public sealed record RoomSettings
{
    public GameMode Mode { get; init; }

    /// <summary>Solo en carrera; la supervivencia dura lo que duren los jugadores.</summary>
    public int Rounds { get; init; } = 10;
    public int SecondsPerRound { get; init; } = 10;
    /// <summary>Una de <see cref="WordCategories.All"/>.</summary>
    public string Category { get; init; } = WordCategories.General;

    /// <summary>Niveles de las palabras; en supervivencia los marca la ronda.</summary>
    public int MinLevel { get; init; } = Word.MinLevel;
    public int MaxLevel { get; init; } = Word.MaxLevel;

    /// <summary>Palabras que hacen falta para empezar.</summary>
    public int MaxRounds => Mode == GameMode.Survival ? SurvivalRules.MaxRounds : Rounds;

    /// <summary>Duración de una ronda; en supervivencia se va acortando.</summary>
    public TimeSpan RoundTime(int roundNumber)
    {
        var first = TimeSpan.FromSeconds(SecondsPerRound);
        return Mode == GameMode.Survival ? SurvivalRules.RoundTime(first, roundNumber) : first;
    }

    /// <summary>Niveles admitidos en una ronda.</summary>
    public (int Min, int Max) Levels(int roundNumber) => Mode == GameMode.Survival
        ? (SurvivalRules.LevelOf(roundNumber), SurvivalRules.LevelOf(roundNumber))
        : (MinLevel, MaxLevel);

    public bool IsValid =>
        Enum.IsDefined(Mode)
        && Rounds is >= 5 and <= 20
        && SecondsPerRound is >= 5 and <= 20
        && WordCategories.All.Contains(Category)
        && MinLevel >= Word.MinLevel
        && MaxLevel <= Word.MaxLevel
        && MinLevel <= MaxLevel;
}
