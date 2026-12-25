namespace YomiGassen.Contracts;

// Los instantes de una repetición son milisegundos desde el inicio de la partida.

public sealed record ReplayView(
    Guid MatchId, string Mode, string Category, long StartedAtMs, int DurationMs,
    IReadOnlyList<ReplayPlayer> Players, IReadOnlyList<ReplayRound> Rounds);

/// <param name="Rank">Puesto final.</param>
public sealed record ReplayPlayer(Guid Id, string Name, bool IsBot, int Rank);

/// <param name="EndMs">Cuándo se reveló la lectura.</param>
/// <param name="LimitMs">Tiempo que había para responder.</param>
/// <param name="Missed">Quienes jugaban la ronda y no acertaron.</param>
public sealed record ReplayRound(
    int Number, string Surface, int Level, int StartMs, int EndMs, int LimitMs,
    IReadOnlyList<string> Readings, string? MeaningEn, IReadOnlyList<ReplayAnswer> Answers, IReadOnlyList<Guid> Missed);

/// <param name="Text">En hiragana; «…» si lo escrito no era una lectura.</param>
/// <param name="Points"><c>null</c> si falló.</param>
public sealed record ReplayAnswer(int AtMs, Guid PlayerId, string Text, int? Points);
