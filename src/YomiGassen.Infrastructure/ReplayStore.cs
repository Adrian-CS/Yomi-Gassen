using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;
using YomiGassen.Core.Answers;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;

namespace YomiGassen.Infrastructure;

/// <summary>Reconstruye una partida a partir de sus eventos.</summary>
public static class ReplayStore
{
    private const int MaxTextLength = 20;

    /// <summary>Lo que hace falta de los ajustes y de los distintos tipos de evento.</summary>
    private sealed record Settings(int SecondsPerRound, string? Category);
    private sealed record Started(int RoundNumber, string Surface, int Level);
    private sealed record Answered(string Answer);
    private sealed record Solved(int Points);
    private sealed record Ended(string[] Readings, string? MeaningEn, Guid[]? Missed);

    public static async Task<ReplayView?> LoadAsync(YomiDbContext db, Guid matchId, CancellationToken ct = default)
    {
        if (await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.Id == matchId, ct) is not { } match)
        {
            return null;
        }

        var players = await db.MatchPlayers.Where(p => p.MatchId == matchId)
            .Join(db.Players, p => p.PlayerId, p => p.Id, (seat, player) => new { seat.FinalRank, player })
            .OrderBy(p => p.FinalRank).ThenBy(p => p.player.Id)
            .Select(p => new ReplayPlayer(p.player.Id, p.player.DisplayName, p.player.IsBot, p.FinalRank))
            .ToListAsync(ct);
        var events = await db.MatchEvents.AsNoTracking().Where(e => e.MatchId == matchId).OrderBy(e => e.Seq).ToListAsync(ct);
        var settings = Read<Settings>(match.Settings);

        return new(
            matchId, match.Mode, settings.Category ?? WordCategories.General, match.StartedAt.ToUnixTimeMilliseconds(),
            (int)(match.EndedAt - match.StartedAt).TotalMilliseconds, players,
            ToRounds(events, new RoomSettings
            {
                Mode = match.Mode == "survival" ? GameMode.Survival : GameMode.Race,
                SecondsPerRound = settings.SecondsPerRound,
            }));
    }

    private static List<ReplayRound> ToRounds(IEnumerable<MatchEventRow> events, RoomSettings settings)
    {
        var rounds = new List<ReplayRound>();
        var answers = new List<ReplayAnswer>();
        (Started Word, int AtMs)? current = null;
        foreach (var e in events)
        {
            switch (e.Type)
            {
                case "round_started":
                    current = (Read<Started>(e.Payload), e.AtMs);
                    answers = [];
                    break;
                case "answer":
                    answers.Add(new(e.AtMs, e.PlayerId!.Value, Readable(Read<Answered>(e.Payload).Answer), Points: null));
                    break;
                case "solved":
                    // Va siempre detrás de la respuesta que acierta.
                    answers[^1] = answers[^1] with { Points = Read<Solved>(e.Payload).Points };
                    break;
                case "round_ended" when current is { } round:
                    var end = Read<Ended>(e.Payload);
                    rounds.Add(new(
                        round.Word.RoundNumber, round.Word.Surface, round.Word.Level, round.AtMs, e.AtMs,
                        (int)settings.RoundTime(round.Word.RoundNumber).TotalMilliseconds,
                        end.Readings, end.MeaningEn, answers, end.Missed ?? []));
                    break;
            }
        }

        return rounds;
    }

    /// <summary>Solo kana: el campo de respuesta no debe servir para dejar mensajes a quien vea la repetición.</summary>
    private static string Readable(string answer)
    {
        var kana = AnswerValidator.Normalize(answer);
        return kana.Length is > 0 and <= MaxTextLength && kana.All(c => c is >= 'ぁ' and <= 'ゖ' or 'ー') ? kana : "…";
    }

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!;
}
