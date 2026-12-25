using System.Diagnostics;
using YomiGassen.Importer;
using YomiGassen.Infrastructure;

const string Usage = """
    Uso: YomiGassen.Importer --jmdict <JMdict_e.gz> --kanjidic <kanjidic2.xml.gz> [--jmnedict <JMnedict.xml.gz>]
                             [--connection <cadena>] [opciones]
         YomiGassen.Importer --sample <words-sample.jsonl> [--connection <cadena>]

      --jmnedict       Añade las categorías de nombres propios: apellidos y estaciones.
      --connection     Conexión a PostgreSQL; por defecto, la variable YOMI_DB.
      --sample         Carga la muestra incluida en el repositorio, solo en las categorías que aún no tengan palabras.
      --dry-run        No toca la base de datos: muestra cuántas palabras hay por nivel y unas cuantas de cada uno.
      --export-sample  No toca la base de datos: genera el archivo que lee --sample.
    """;

var options = new Dictionary<string, string>();
var dryRun = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--jmdict" or "--jmnedict" or "--kanjidic" or "--connection" or "--sample" or "--export-sample" when i + 1 < args.Length:
            options[args[i]] = args[++i];
            break;
        case "--dry-run":
            dryRun = true;
            break;
        default:
            return Fail($"Opción no reconocida o sin valor: {args[i]}");
    }
}

var connection = options.GetValueOrDefault("--connection") ?? Environment.GetEnvironmentVariable("YOMI_DB");
var export = options.GetValueOrDefault("--export-sample");
if (!dryRun && export is null && string.IsNullOrWhiteSpace(connection))
{
    return Fail("Falta la conexión: usa --connection o la variable YOMI_DB.");
}

if (new[] { "--jmdict", "--jmnedict", "--kanjidic", "--sample" }.Select(options.GetValueOrDefault)
    .FirstOrDefault(path => path is not null && !File.Exists(path)) is { } missing)
{
    return Fail($"No existe el archivo {missing}");
}

var clock = Stopwatch.StartNew();
IReadOnlyList<WordRow> words;
if (options.TryGetValue("--sample", out var sample))
{
    words = WordSample.Load(sample);
}
else if (options.TryGetValue("--jmdict", out var jmdict) && options.TryGetValue("--kanjidic", out var kanjidic))
{
    var kanji = new KanjiText(DictionaryReader.ReadKanjiGrades(kanjidic));
    var excluded = ExclusionList.Load();
    words = new WordSelector(kanji, excluded).Select(DictionaryReader.ReadJmdict(jmdict));
    if (options.TryGetValue("--jmnedict", out var jmnedict))
    {
        words = [.. words, .. new NameSelector(kanji, excluded).Select(DictionaryReader.ReadJmnedict(jmnedict))];
    }
}
else
{
    return Fail("Faltan --jmdict y --kanjidic, o --sample.");
}

Console.WriteLine($"{words.Count} palabras jugables ({clock.Elapsed.TotalSeconds:F1} s)");

if (export is not null)
{
    WordSample.Save(export, words);
    return 0;
}

if (dryRun)
{
    foreach (var level in words.GroupBy(w => (w.Category, w.Level)).OrderBy(g => g.Key))
    {
        Console.WriteLine($"\n{level.Key.Category}, nivel {level.Key.Level}: {level.Count()}");
        foreach (var word in Random.Shared.GetItems(level.ToArray(), 12).DistinctBy(w => w.Id))
        {
            Console.WriteLine($"  {word.Surface}  {string.Join("・", word.Readings)}  {word.MeaningEn}");
        }
    }

    return 0;
}

foreach (var category in words.GroupBy(w => w.Category))
{
    if (sample is not null && await WordImportStore.HasWordsAsync(connection!, category.Key))
    {
        Console.WriteLine($"{category.Key}: ya hay palabras; la muestra no hace falta.");
        continue;
    }

    var result = await WordImportStore.SyncAsync(connection!, category.Key, [.. category]);
    Console.WriteLine(
        $"{category.Key}: {result.Inserted} nuevas, {result.Updated} actualizadas, {result.Deleted} retiradas, "
        + $"{result.Unchanged} sin cambios ({clock.Elapsed.TotalSeconds:F1} s)");
}

return 0;

static int Fail(string message)
{
    Console.Error.WriteLine($"{message}\n\n{Usage}");
    return 1;
}
