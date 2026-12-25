using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using YomiGassen.Core.Words;
using YomiGassen.Infrastructure;

namespace YomiGassen.Importer;

/// <summary>Muestra de palabras incluida en el repositorio, para jugar sin descargar los diccionarios.</summary>
public static class WordSample
{
    private const int WordsPerLevel = 150;
    private const int NamesPerLevel = 60;

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Item(int Id, string Surface, string[] Readings, string? MeaningEn, short Level, int? Frequency,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Category = null);

    public static IReadOnlyList<WordRow> Load(string path) =>
        [.. File.ReadLines(path).Where(line => line.Length > 0).Select(line =>
        {
            var item = JsonSerializer.Deserialize<Item>(line, Json)!;
            return new WordRow
            {
                Id = item.Id, Surface = item.Surface, Readings = item.Readings,
                MeaningEn = item.MeaningEn, Level = item.Level, Frequency = item.Frequency,
                Category = item.Category ?? WordCategories.General,
            };
        })];

    /// <summary>Un JSON por línea, con palabras repartidas a intervalos regulares dentro de cada categoría y nivel.</summary>
    public static void Save(string path, IEnumerable<WordRow> words) => File.WriteAllLines(path, words
        .GroupBy(w => (w.Category, w.Level))
        .OrderBy(group => group.Key)
        .SelectMany(group =>
        {
            var size = group.Key.Category == WordCategories.General ? WordsPerLevel : NamesPerLevel;
            return group.Where((_, i) => i % Math.Max(1, group.Count() / size) == 0).Take(size);
        })
        .Select(w => JsonSerializer.Serialize(
            new Item(w.Id, w.Surface, w.Readings, w.MeaningEn, w.Level, w.Frequency,
                w.Category == WordCategories.General ? null : w.Category), Json)));
}
