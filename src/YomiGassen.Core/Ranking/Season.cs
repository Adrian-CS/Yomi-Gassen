namespace YomiGassen.Core.Ranking;

/// <summary>Temporada de tres meses: los trimestres naturales, en UTC.</summary>
/// <param name="Id">Trimestres desde el año 0; los de temporadas seguidas son consecutivos.</param>
public readonly record struct Season(int Id)
{
    public static Season At(DateTimeOffset instant)
    {
        var utc = instant.UtcDateTime;
        return new((utc.Year * 4) + ((utc.Month - 1) / 3));
    }

    public int Year => Id / 4;
    public int Quarter => (Id % 4) + 1;
    public string Name => $"{Year}-{Quarter}";
    public DateTimeOffset StartsAt => new(Year, ((Quarter - 1) * 3) + 1, 1, 0, 0, 0, TimeSpan.Zero);
    public DateTimeOffset EndsAt => StartsAt.AddMonths(3);
}
