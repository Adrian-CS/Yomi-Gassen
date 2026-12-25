using YomiGassen.Core.Ranking;

namespace YomiGassen.Infrastructure;

public sealed class SeasonRow
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
}

/// <summary>Puntuación de un jugador en una temporada. Las filas de temporadas pasadas ya no cambian.</summary>
public sealed class RatingRow
{
    public int SeasonId { get; set; }
    public Guid PlayerId { get; set; }
    public double Rating { get; set; }
    public double Deviation { get; set; }
    public double Volatility { get; set; }

    /// <summary>Columna calculada por PostgreSQL: rating − 2 × deviation.</summary>
    public double Visible { get; private set; }
    public int Games { get; set; }

    public Rating ToRating() => new(Rating, Deviation, Volatility);
}
