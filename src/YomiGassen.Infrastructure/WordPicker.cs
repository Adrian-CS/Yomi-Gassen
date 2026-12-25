using Microsoft.EntityFrameworkCore;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;

namespace YomiGassen.Infrastructure;

public static class WordPicker
{
    /// <summary>Una palabra distinta por ronda, al azar. Puede devolver menos si no hay suficientes.</summary>
    public static async Task<IReadOnlyList<Word>> PickAsync(
        YomiDbContext db, RoomSettings settings, CancellationToken ct = default)
    {
        var words = new List<Word>();

        // Las rondas seguidas con los mismos niveles se eligen juntas; en carrera son todas.
        foreach (var rounds in Enumerable.Range(1, settings.MaxRounds).GroupBy(settings.Levels).OrderBy(g => g.Key))
        {
            var (min, max) = rounds.Key;
            var rows = await db.Words.AsNoTracking()
                .Where(w => w.Category == settings.Category && w.Level >= min && w.Level <= max)
                .OrderBy(_ => EF.Functions.Random())
                .Take(rounds.Count())
                .ToListAsync(ct);
            words.AddRange(rows.Select(w => new Word(w.Id, w.Surface, w.Readings, w.MeaningEn, w.Level)));
        }

        return words;
    }
}
