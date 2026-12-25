using YomiGassen.Core.Words;

namespace YomiGassen.Core.Game;

public sealed record RoomSettings
{
    public int Rounds { get; init; } = 10;
    public int SecondsPerRound { get; init; } = 10;
    public string Category { get; init; } = "general";
    public int MinLevel { get; init; } = Word.MinLevel;
    public int MaxLevel { get; init; } = Word.MaxLevel;

    public TimeSpan RoundTime => TimeSpan.FromSeconds(SecondsPerRound);

    public bool IsValid =>
        Rounds is >= 5 and <= 20
        && SecondsPerRound is >= 5 and <= 20
        && !string.IsNullOrWhiteSpace(Category)
        && MinLevel >= Word.MinLevel
        && MaxLevel <= Word.MaxLevel
        && MinLevel <= MaxLevel;
}
