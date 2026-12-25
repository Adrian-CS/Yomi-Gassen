using System.Diagnostics;
using YomiGassen.Importer;
using YomiGassen.Infrastructure;

const string Usage = """
    Uso: YomiGassen.Importer --jmdict <JMdict_e.gz> --kanjidic <kanjidic2.xml.gz> [--connection <cadena>] [--dry-run]

      --connection  Conexión a PostgreSQL; por defecto, la variable YOMI_DB.
      --dry-run     No toca la base de datos: muestra cuántas palabras hay por nivel y una muestra de cada uno.
    """;

string? jmdict = null, kanjidic = null, connection = Environment.GetEnvironmentVariable("YOMI_DB");
var dryRun = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--jmdict" when i + 1 < args.Length: jmdict = args[++i]; break;
        case "--kanjidic" when i + 1 < args.Length: kanjidic = args[++i]; break;
        case "--connection" when i + 1 < args.Length: connection = args[++i]; break;
        case "--dry-run": dryRun = true; break;
        default: return Fail($"Opción no reconocida o sin valor: {args[i]}");
    }
}

if (jmdict is null || kanjidic is null)
{
    return Fail("Faltan --jmdict o --kanjidic.");
}

if (!dryRun && string.IsNullOrWhiteSpace(connection))
{
    return Fail("Falta la conexión: usa --connection, la variable YOMI_DB o --dry-run.");
}

if (new[] { jmdict, kanjidic }.FirstOrDefault(path => !File.Exists(path)) is { } missing)
{
    return Fail($"No existe el archivo {missing}");
}

var clock = Stopwatch.StartNew();
var selector = new WordSelector(DictionaryReader.ReadKanjiGrades(kanjidic), ExclusionList.Load());
var words = selector.Select(DictionaryReader.ReadJmdict(jmdict));
Console.WriteLine($"{words.Count} palabras jugables ({clock.Elapsed.TotalSeconds:F1} s)");

if (dryRun)
{
    foreach (var level in words.GroupBy(w => w.Level).OrderBy(g => g.Key))
    {
        Console.WriteLine($"\nNivel {level.Key}: {level.Count()}");
        foreach (var word in Random.Shared.GetItems(level.ToArray(), 12).DistinctBy(w => w.Id))
        {
            Console.WriteLine($"  {word.Surface}  {string.Join("・", word.Readings)}  {word.MeaningEn}");
        }
    }

    return 0;
}

var result = await WordImportStore.SyncAsync(connection!, "general", words);
Console.WriteLine(
    $"{result.Inserted} nuevas, {result.Updated} actualizadas, {result.Deleted} retiradas, "
    + $"{result.Unchanged} sin cambios ({clock.Elapsed.TotalSeconds:F1} s)");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine($"{message}\n\n{Usage}");
    return 1;
}
