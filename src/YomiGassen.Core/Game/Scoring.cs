namespace YomiGassen.Core.Game;

public static class Scoring
{
    private static readonly int[] OrderBonus = [30, 20, 10];

    /// <summary>100 + ⌊100·(T − t)/T⌋ + bonus de orden; ×1,5 en palabras difíciles (redondeando hacia abajo).</summary>
    /// <param name="order">Puesto en acertar, empezando en 1.</param>
    public static int RoundPoints(TimeSpan elapsed, TimeSpan roundTime, int order, bool isHard)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(roundTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 1);

        var total = roundTime.Ticks;
        var remaining = Math.Clamp(total - elapsed.Ticks, 0, total);
        var points = 100 + (int)(100 * remaining / total);
        if (order <= OrderBonus.Length)
        {
            points += OrderBonus[order - 1];
        }

        return isHard ? points * 3 / 2 : points;
    }
}
