using System.Text.Encodings.Web;
using System.Text.Json;
using YomiGassen.Infrastructure;

namespace YomiGassen.Importer;

/// <summary>Muestra de palabras incluida en el repositorio, para jugar sin descargar los diccionarios.</summary>
public static class WordSample
{
    private const int PerLevel = 150;

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Item(int Id, string Surface, string[] Readings, string? MeaningEn, short Level, int? Frequency);

    public static IReadOnlyList<WordRow> Load(string path) =>
        [.. File.ReadLines(path).Where(line => line.Length > 0).Select(line =>
        {
            var item = JsonSerializer.Deserialize<Item>(line, Json)!;
            return new WordRow
            {
                Id = item.Id, Surface = item.Surface, Readings = item.Readings,
                MeaningEn = item.MeaningEn, Level = item.Level, Frequency = item.Frequency,
            };
        })];

    /// <summary>Un JSON por línea, con palabras repartidas a intervalos regulares dentro de cada nivel.</summary>
    public static void Save(string path, IEnumerable<WordRow> words) => File.WriteAllLines(path, words
        .GroupBy(w => w.Level)
        .OrderBy(level => level.Key)
        .SelectMany(level => level.Where((_, i) => i % Math.Max(1, level.Count() / PerLevel) == 0).Take(PerLevel))
        .Select(w => JsonSerializer.Serialize(new Item(w.Id, w.Surface, w.Readings, w.MeaningEn, w.Level, w.Frequency), Json)));
}
