using YomiGassen.Core.Words;

namespace YomiGassen.Infrastructure;

/// <summary>Fila de la tabla words.</summary>
public sealed class WordRow
{
    /// <summary>ent_seq de JMdict.</summary>
    public int Id { get; set; }
    public required string Surface { get; set; }
    public required string[] Readings { get; set; }
    public string? MeaningEn { get; set; }

    /// <summary>Frase de ejemplo de Tatoeba y su autor; el importador de JMdict no los toca.</summary>
    public string? ExampleJa { get; set; }
    public string? ExampleAuthor { get; set; }
    public string Category { get; set; } = WordCategories.General;
    public short Level { get; set; }

    /// <summary>Grupo nfXX de JMdict (1 = las 500 más frecuentes); <c>null</c> si no tiene.</summary>
    public int? Frequency { get; set; }
}
