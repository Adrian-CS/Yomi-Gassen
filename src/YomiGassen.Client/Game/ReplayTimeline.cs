using YomiGassen.Contracts;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Game;

/// <param name="Answer">Lo último que ha escrito en la ronda.</param>
/// <param name="Gain">Puntos de la ronda, si ya ha acertado.</param>
public sealed record ReplaySeat(ReplayPlayer Player, int Score, int? Lives, string? Answer, int? Gain);

/// <param name="Round"><c>null</c> durante la cuenta atrás.</param>
/// <param name="IsRevealed">¿Se ve ya la lectura?</param>
/// <param name="TimeLeft">De 1 a 0.</param>
public sealed record ReplayFrame(ReplayRound? Round, bool IsRevealed, double TimeLeft, IReadOnlyList<ReplaySeat> Seats);

/// <summary>Calcula cómo estaba la partida en cualquier instante; así se puede avanzar y retroceder sin más.</summary>
public sealed class ReplayTimeline(ReplayView replay)
{
    public int DurationMs => replay.DurationMs;

    public ReplayFrame At(int ms)
    {
        var round = replay.Rounds.LastOrDefault(r => r.StartMs <= ms);
        var seats = replay.Players.Select(player =>
        {
            var answers = replay.Rounds.SelectMany(r => r.Answers).Where(a => a.PlayerId == player.Id && a.AtMs <= ms).ToList();
            var current = round is null ? [] : answers.Where(a => a.AtMs >= round.StartMs).ToList();
            var missed = replay.Rounds.Count(r => r.EndMs <= ms && r.Missed.Contains(player.Id));
            return new ReplaySeat(
                player,
                answers.Sum(a => a.Points ?? 0),
                replay.Mode == "survival" ? Math.Max(0, SurvivalRules.Lives - missed) : null,
                current.LastOrDefault()?.Text,
                current.LastOrDefault()?.Points);
        });
        return new(
            round,
            round is not null && ms >= round.EndMs,
            round is null ? 1 : Math.Clamp(1 - ((double)(Math.Min(ms, round.EndMs) - round.StartMs) / round.LimitMs), 0, 1),
            [.. seats.OrderBy(s => s.Lives == 0).ThenByDescending(s => s.Score)]);
    }

    public int NextRound(int ms) => replay.Rounds.FirstOrDefault(r => r.StartMs > ms)?.StartMs ?? DurationMs;

    /// <summary>Al principio de la ronda o, si acaba de empezar, al de la anterior.</summary>
    public int PreviousRound(int ms)
    {
        const int JustStartedMs = 1500;
        return replay.Rounds.LastOrDefault(r => r.StartMs < ms - JustStartedMs)?.StartMs ?? 0;
    }
}
