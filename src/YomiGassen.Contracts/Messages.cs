using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Contracts;

// Todos los instantes viajan como hora del servidor en milisegundos Unix.

/// <summary>Identidad de invitado; el token se guarda en el navegador y autentica la conexión.</summary>
public sealed record GuestSession(Guid PlayerId, string Token);

public sealed record CreateRoomResult(RoomError Error, string? Code);

/// <param name="Lives">Solo durante una partida de supervivencia.</param>
public sealed record PlayerView(Guid Id, string Name, BotDifficulty? Bot, bool IsReady, bool IsConnected, int Score, int? Lives = null);

public sealed record RoomView(
    string Code, RoomState State, RoomSettings Settings, Guid HostId, IReadOnlyList<PlayerView> Players,
    bool IsRanked = false)
{
    public bool Equals(RoomView? other) =>
        other is not null && Code == other.Code && State == other.State && Settings == other.Settings
        && HostId == other.HostId && IsRanked == other.IsRanked && Players.SequenceEqual(other.Players);

    public override int GetHashCode() => HashCode.Combine(Code, State, Settings, HostId, Players.Count);
}

/// <summary>Palabra de la ronda; nunca incluye sus lecturas.</summary>
public sealed record RoundView(int RoundId, int Number, string Surface, int Level, long DeadlineMs);

public sealed record SolveView(int RoundId, Guid PlayerId, int Order, int Points);

public sealed record RoundResult(
    int RoundId, IReadOnlyList<string> Readings, string? MeaningEn, IReadOnlyList<Standing> Standings);

/// <param name="Ratings">Cambios de puntuación, cuando ya se han guardado; <c>null</c> si aún no o si no cuenta.</param>
public sealed record GameResult(
    Guid MatchId, IReadOnlyList<Standing> Standings, IReadOnlyList<RatingChange>? Ratings = null);

/// <summary>Estado completo de la sala, para quien entra o se reconecta.</summary>
public sealed record RoomSnapshot(
    RoomView Room, long PhaseEndsAtMs, RoundView? Round, IReadOnlyList<SolveView> Solves,
    RoundResult? Result, GameResult? Game);
