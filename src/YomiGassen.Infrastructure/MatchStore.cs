using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;
using YomiGassen.Core.Ranking;

namespace YomiGassen.Infrastructure;

public static class MatchStore
{
    /// <summary>
    /// Guarda la partida entera y, si es clasificatoria, las nuevas puntuaciones, en una transacción.
    /// Repetirlo con la misma partida no cambia nada.
    /// </summary>
    /// <returns>Los cambios de puntuación; vacío si la partida no cuenta.</returns>
    public static async Task<IReadOnlyList<RatingChange>> SaveAsync(
        YomiDbContext db, MatchRow match, IEnumerable<PlayerRow> players, bool ranked, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Matches.AnyAsync(m => m.Id == match.Id, ct))
        {
            return Changes(await db.MatchPlayers.AsNoTracking().Where(p => p.MatchId == match.Id).ToListAsync(ct));
        }

        // En orden de id, para que dos partidas con jugadores comunes no se bloqueen entre sí. El «upsert»
        // retiene la fila del jugador hasta el final: sus puntuaciones se actualizan de una en una.
        foreach (var player in players.OrderBy(p => p.Id))
        {
            await db.Database.ExecuteSqlAsync($"""
                insert into players (id, display_name, is_bot) values ({player.Id}, {player.DisplayName}, {player.IsBot})
                on conflict (id) do update set display_name = excluded.display_name
                """, ct);
        }

        if (ranked)
        {
            await RateAsync(db, match, ct);
        }

        db.Matches.Add(match);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Changes(match.Players);
    }

    /// <summary>Puntuación con la que un jugador afronta la temporada actual.</summary>
    public static async Task<Rating> CurrentRatingAsync(
        YomiDbContext db, Guid playerId, Season season, CancellationToken ct = default) =>
        (await LoadRatingsAsync(db, [playerId], season, ct)).GetValueOrDefault(playerId, Rating.Initial);

    private static async Task RateAsync(YomiDbContext db, MatchRow match, CancellationToken ct)
    {
        var season = Season.At(match.EndedAt);
        await db.Database.ExecuteSqlAsync($"""
            insert into seasons (id, name, starts_at, ends_at)
            values ({season.Id}, {season.Name}, {season.StartsAt}, {season.EndsAt})
            on conflict (id) do nothing
            """, ct);
        match.SeasonId = season.Id;

        var known = await LoadRatingsAsync(db, [.. match.Players.Select(p => p.PlayerId)], season, ct);
        var before = match.Players.Select(p => known.GetValueOrDefault(p.PlayerId, Rating.Initial)).ToList();
        var after = Glicko2.UpdateMatch([.. match.Players.Select((p, i) => (before[i], (int)p.FinalRank))]);

        for (var i = 0; i < match.Players.Count; i++)
        {
            var (player, rating) = (match.Players[i], after[i]);
            player.RatingBefore = (float)before[i].Visible;
            player.RatingAfter = (float)rating.Visible;
            await db.Database.ExecuteSqlAsync($"""
                insert into ratings (season_id, player_id, rating, deviation, volatility, games)
                values ({season.Id}, {player.PlayerId}, {rating.Value}, {rating.Deviation}, {rating.Volatility}, 1)
                on conflict (season_id, player_id) do update set
                  rating = excluded.rating, deviation = excluded.deviation, volatility = excluded.volatility,
                  games = ratings.games + 1
                """, ct);
        }
    }

    /// <summary>La de esta temporada o, si aún no han jugado, la última que tuvieran con más incertidumbre.</summary>
    private static async Task<Dictionary<Guid, Rating>> LoadRatingsAsync(
        YomiDbContext db, Guid[] players, Season season, CancellationToken ct)
    {
        var rows = await db.Ratings.AsNoTracking()
            .Where(r => players.Contains(r.PlayerId) && r.SeasonId <= season.Id)
            .ToListAsync(ct);
        return rows.GroupBy(r => r.PlayerId).ToDictionary(g => g.Key, g =>
        {
            var last = g.MaxBy(r => r.SeasonId)!;
            return last.ToRating().CarryOver(season.Id - last.SeasonId);
        });
    }

    private static List<RatingChange> Changes(IEnumerable<MatchPlayerRow> players) =>
        [.. players.Where(p => p.RatingAfter is not null).Select(p => new RatingChange(
            p.PlayerId, (int)MathF.Round(p.RatingBefore!.Value), (int)MathF.Round(p.RatingAfter!.Value)))];
}
