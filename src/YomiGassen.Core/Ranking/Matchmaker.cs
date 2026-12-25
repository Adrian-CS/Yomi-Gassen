namespace YomiGassen.Core.Ranking;

public sealed record QueuedPlayer(Guid Id, double Rating, DateTimeOffset Since);

/// <summary>
/// Forma grupos de habilidad parecida. Cuanto más espera alguien, más diferencia y menos rivales acepta.
/// </summary>
public static class Matchmaker
{
    public const int MinPlayers = 2;

    /// <summary>Con este número se empieza sin esperar a nadie más.</summary>
    public const int IdealPlayers = 4;
    public const int MaxPlayers = 8;

    /// <summary>Espera a partir de la cual se conforma con <see cref="MinPlayers"/>.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const double BaseTolerance = 150;
    private const double TolerancePerSecond = 25;

    public static IReadOnlyList<IReadOnlyList<QueuedPlayer>> FindGroups(
        IEnumerable<QueuedPlayer> queue, DateTimeOffset now)
    {
        var waiting = queue.OrderBy(p => p.Since).ThenBy(p => p.Id).ToList();
        var groups = new List<IReadOnlyList<QueuedPlayer>>();

        for (var i = 0; i < waiting.Count;)
        {
            // Manda la tolerancia de quien más ha esperado; así nadie se queda en la cola para siempre.
            var oldest = waiting[i];
            var waited = now - oldest.Since;
            var tolerance = BaseTolerance + (TolerancePerSecond * waited.TotalSeconds);
            var group = waiting.Skip(i)
                .Where(p => Math.Abs(p.Rating - oldest.Rating) <= tolerance)
                .OrderBy(p => Math.Abs(p.Rating - oldest.Rating))
                .ThenBy(p => p.Since)
                .Take(MaxPlayers)
                .ToList();

            if (group.Count >= IdealPlayers || (group.Count >= MinPlayers && waited >= Patience))
            {
                groups.Add(group);
                waiting.RemoveAll(group.Contains);
            }
            else
            {
                i++;
            }
        }

        return groups;
    }
}
