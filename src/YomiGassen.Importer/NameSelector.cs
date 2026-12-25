using YomiGassen.Core.Answers;
using YomiGassen.Core.Words;
using YomiGassen.Infrastructure;

namespace YomiGassen.Importer;

/// <summary>
/// Elige los nombres propios jugables de JMnedict: estaciones y apellidos. Los topónimos se quedan fuera: hay
/// 180.000, la mayoría aldeas, y nada en el archivo indica cuáles son conocidos.
/// </summary>
public sealed class NameSelector(KanjiText kanji, IReadOnlySet<string> excluded)
{
    /// <summary>
    /// JMnedict no trae frecuencias, pero sí 50.000 personas conocidas: un apellido entra si lo llevan al menos
    /// estas, y su lectura principal es la que más se repite entre ellas.
    /// </summary>
    public const int MinBearers = 3;
    private const int CommonBearers = 16;
    private const int MaxSurnameLength = 4;
    private const string StationKanji = "駅";
    private const string StationReading = "えき";

    public IReadOnlyList<WordRow> Select(IEnumerable<NameEntry> entries)
    {
        var names = entries.ToList();
        return [.. Stations(names), .. Surnames(names)];
    }

    /// <summary>Sin el 駅 final, que no aporta nada. Las estaciones homónimas suman sus lecturas.</summary>
    private IEnumerable<WordRow> Stations(List<NameEntry> names) => names
        .Where(n => n.Types.Contains("station"))
        .SelectMany(n => n.Kanji.Where(k => k.EndsWith(StationKanji, StringComparison.Ordinal)).Select(k => (
            Entry: n,
            Surface: k[..^StationKanji.Length],
            Readings: n.ReadingsFor(k)
                .Where(r => r.EndsWith(StationReading, StringComparison.Ordinal) && r.Length > StationReading.Length)
                .Select(r => r[..^StationReading.Length]).ToList())))
        .Where(s => s.Readings.Count > 0 && IsPlayable(s.Surface))
        .GroupBy(s => s.Surface)
        .Select(group => ToRow(
            group.First().Entry, group.Key, group.SelectMany(s => s.Readings), WordCategories.Station, adjustment: 0))
        .DistinctBy(w => w.Id);

    private IEnumerable<WordRow> Surnames(List<NameEntry> names)
    {
        var surnames = new Dictionary<string, List<(NameEntry Entry, string Reading)>>();
        foreach (var name in names.Where(n => n.Types.Contains("surname")))
        {
            foreach (var surface in name.Kanji.Where(IsPlayable))
            {
                if (!surnames.TryGetValue(surface, out var known))
                {
                    surnames[surface] = known = [];
                }

                known.AddRange(name.ReadingsFor(surface).Select(r => (name, r)));
            }
        }

        var bearers = names.Where(n => n.Types.Contains("person") && n.Kanji.Count > 0)
            .Select(person => SurnameOf(person, surnames))
            .OfType<(string Surface, string Reading)>()
            .GroupBy(s => s.Surface);

        foreach (var people in bearers.Where(p => p.Count() >= MinBearers))
        {
            var popularity = people.CountBy(p => p.Reading).ToDictionary();
            var readings = surnames[people.Key].OrderByDescending(r => popularity.GetValueOrDefault(r.Reading)).ToList();
            yield return ToRow(
                readings[0].Entry, people.Key, readings.Select(r => r.Reading), WordCategories.Surname,
                people.Count() >= CommonBearers ? -1 : 0);
        }
    }

    /// <summary>El apellido más largo con el que empiezan a la vez la escritura y la lectura del nombre completo.</summary>
    private static (string Surface, string Reading)? SurnameOf(
        NameEntry person, Dictionary<string, List<(NameEntry Entry, string Reading)>> surnames)
    {
        var (fullName, fullReading) = (person.Kanji[0], person.Readings[0].Text);
        for (var length = Math.Min(MaxSurnameLength, fullName.Length - 1); length > 0; length--)
        {
            var reading = surnames.GetValueOrDefault(fullName[..length])?.Select(r => r.Reading)
                .Where(r => r.Length < fullReading.Length && fullReading.StartsWith(r, StringComparison.Ordinal))
                .MaxBy(r => r.Length);
            if (reading is not null)
            {
                return (fullName[..length], reading);
            }
        }

        return null;
    }

    private bool IsPlayable(string surface) => !excluded.Contains(surface) && kanji.IsPlayable(surface);

    private WordRow ToRow(NameEntry entry, string surface, IEnumerable<string> readings, string category, int adjustment) => new()
    {
        Id = entry.Id,
        Surface = surface,
        Readings = [.. readings.DistinctBy(AnswerValidator.Normalize)],
        MeaningEn = entry.Translation,
        Category = category,
        Level = kanji.LevelOf(surface, adjustment),
    };
}
