namespace YomiGassen.Core.Words;

/// <summary>Palabra jugable. <see cref="Readings"/> solo existe en el servidor hasta el fin de la ronda.</summary>
/// <param name="Id">ent_seq de JMdict.</param>
/// <param name="Readings">Lecturas aceptadas; la primera es la principal.</param>
/// <param name="Level">De 1 (fácil) a 6 (difícil).</param>
public sealed record Word(int Id, string Surface, IReadOnlyList<string> Readings, string? MeaningEn, int Level)
{
    public const int MinLevel = 1;
    public const int MaxLevel = 6;

    /// <summary>Desde este nivel la palabra cuenta como difícil y multiplica los puntos.</summary>
    public const int HardLevel = 5;

    public bool IsHard => Level >= HardLevel;
}
