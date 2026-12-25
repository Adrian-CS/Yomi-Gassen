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
        var rows = await db.Words.AsNoTracking()
            .Where(w => w.Category == settings.Category && w.Level >= settings.MinLevel && w.Level <= settings.MaxLevel)
            .OrderBy(_ => EF.Functions.Random())
            .Take(settings.Rounds)
            .ToListAsync(ct);

        return [.. rows.Select(w => new Word(w.Id, w.Surface, w.Readings, w.MeaningEn, w.Level))];
    }
}
