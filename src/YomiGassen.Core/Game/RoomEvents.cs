namespace YomiGassen.Core.Game;

/// <summary>
/// Hecho ocurrido en una partida. La lista completa es lo que se guardará en match_events.
/// </summary>
/// <param name="At">Tiempo transcurrido desde que el anfitrión inició la partida.</param>
public abstract record RoomEvent(int Seq, TimeSpan At)
{
    /// <summary>
    /// <c>false</c> si contiene datos que no se pueden difundir a la sala, como el texto de una respuesta.
    /// </summary>
    public virtual bool IsPublic => true;
}

public sealed record CountdownStarted(int Seq, TimeSpan At, DateTimeOffset RoundStartsAt) : RoomEvent(Seq, At);

/// <summary>Anuncia la palabra sin sus lecturas.</summary>
public sealed record RoundStarted(
    int Seq, TimeSpan At, int RoundId, int RoundNumber, int WordId, string Surface, int Level, DateTimeOffset Deadline)
    : RoomEvent(Seq, At);

public sealed record AnswerSubmitted(int Seq, TimeSpan At, int RoundId, Guid PlayerId, string Answer, bool Correct)
    : RoomEvent(Seq, At)
{
    public override bool IsPublic => false;
}

public sealed record PlayerSolved(int Seq, TimeSpan At, int RoundId, Guid PlayerId, int Order, int Points)
    : RoomEvent(Seq, At);

/// <param name="Missed">Quienes jugaban la ronda y no acertaron; en supervivencia pierden una vida.</param>
public sealed record RoundEnded(
    int Seq, TimeSpan At, int RoundId, int WordId, string Surface, IReadOnlyList<string> Readings, string? MeaningEn,
    IReadOnlyList<Guid> Missed, IReadOnlyList<Standing> Standings)
    : RoomEvent(Seq, At);

public sealed record GameEnded(int Seq, TimeSpan At, IReadOnlyList<Standing> Standings) : RoomEvent(Seq, At);

/// <param name="Rank">Empieza en 1; quienes empatan comparten puesto. En supervivencia manda haber aguantado más rondas.</param>
public sealed record Standing(Guid PlayerId, string DisplayName, int Score, int Rank);
