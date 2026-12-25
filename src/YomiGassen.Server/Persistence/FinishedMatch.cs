using System.Globalization;
using System.Text.Json;
using YomiGassen.Core.Game;
using YomiGassen.Infrastructure;

namespace YomiGassen.Server.Persistence;

public sealed record Participant(Guid Id, string Name, bool IsBot);

/// <summary>Copia inmutable de una partida terminada, lista para guardarse fuera del actor de la sala.</summary>
public sealed record FinishedMatch(
    Guid Id, bool IsRanked, RoomSettings Settings, ulong BotSeed, DateTimeOffset StartedAt,
    IReadOnlyList<Participant> Participants, IReadOnlyList<RoomEvent> Events)
{
    public IEnumerable<PlayerRow> ToPlayerRows() =>
        Participants.Select(p => new PlayerRow { Id = p.Id, DisplayName = p.Name, IsBot = p.IsBot });

    public MatchRow ToRow()
    {
        var ending = (GameEnded)Events[^1];
        return new MatchRow
        {
            Id = Id,
            Mode = IsRanked ? "ranked" : Settings.Mode == GameMode.Survival ? "survival" : "race",
            Settings = Json(new
            {
                Settings.Rounds,
                Settings.SecondsPerRound,
                Settings.Category,
                Settings.MinLevel,
                Settings.MaxLevel,
                BotSeed = BotSeed.ToString(CultureInfo.InvariantCulture), // no cabe en un número de JavaScript
            }),
            StartedAt = StartedAt,
            EndedAt = StartedAt + ending.At,
            Players = [.. ending.Standings.Select(s =>
                new MatchPlayerRow { PlayerId = s.PlayerId, FinalRank = (short)s.Rank, Score = s.Score })],
            Events = [.. Events.Select(ToRow)],
        };
    }

    private static MatchEventRow ToRow(RoomEvent e)
    {
        var (type, playerId, payload) = e switch
        {
            CountdownStarted => ("countdown_started", (Guid?)null, Json(new { })),
            RoundStarted r => ("round_started", null, Json(new { r.RoundNumber, r.WordId, r.Surface, r.Level })),
            AnswerSubmitted a => ("answer", a.PlayerId, Json(new { a.Answer, a.Correct })),
            PlayerSolved s => ("solved", s.PlayerId, Json(new { s.Order, s.Points })),
            RoundEnded r => ("round_ended", null, Json(new { r.WordId, r.Surface, r.Readings, r.MeaningEn, r.Missed, r.Standings })),
            GameEnded g => ("game_ended", null, Json(new { g.Standings })),
            _ => throw new InvalidOperationException($"Evento sin representación: {e.GetType().Name}"),
        };
        return new() { Seq = e.Seq, AtMs = (int)e.At.TotalMilliseconds, Type = type, PlayerId = playerId, Payload = payload };
    }

    private static string Json(object value)
    {
        // PostgreSQL no admite el carácter nulo en jsonb, y las respuestas son texto arbitrario.
        return JsonSerializer.Serialize(value, JsonSerializerOptions.Web).Replace("\\u0000", "", StringComparison.Ordinal);
    }
}
