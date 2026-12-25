using Microsoft.EntityFrameworkCore;

namespace YomiGassen.Infrastructure;

public static class MatchStore
{
    /// <summary>Guarda la partida entera en una transacción. Repetirlo con la misma partida no hace nada.</summary>
    public static async Task SaveAsync(
        YomiDbContext db, MatchRow match, IEnumerable<PlayerRow> players, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Matches.AnyAsync(m => m.Id == match.Id, ct))
        {
            return;
        }

        // En orden de id, para que dos partidas con jugadores comunes no se bloqueen entre sí.
        foreach (var player in players.OrderBy(p => p.Id))
        {
            await db.Database.ExecuteSqlAsync($"""
                insert into players (id, display_name, is_bot) values ({player.Id}, {player.DisplayName}, {player.IsBot})
                on conflict (id) do update set display_name = excluded.display_name
                """, ct);
        }

        db.Matches.Add(match);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
