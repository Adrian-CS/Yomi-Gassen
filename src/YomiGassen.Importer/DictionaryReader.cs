using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace YomiGassen.Importer;

public sealed record KanjiForm(string Text, IReadOnlySet<string> Info, IReadOnlySet<string> Priority);

/// <param name="RestrictedTo">Escrituras a las que se limita la lectura; vacío si vale para todas.</param>
public sealed record ReadingForm(
    string Text, IReadOnlySet<string> Info, IReadOnlySet<string> Priority, IReadOnlySet<string> RestrictedTo, bool NoKanji);

/// <param name="Misc">Etiquetas de uso de todas las acepciones (vulg, derog, arch…).</param>
/// <param name="Glosses">Glosas en inglés de la primera acepción.</param>
public sealed record DictionaryEntry(
    int Id, IReadOnlyList<KanjiForm> Kanji, IReadOnlyList<ReadingForm> Readings,
    IReadOnlySet<string> Misc, IReadOnlyList<string> Glosses);

/// <param name="Types">Códigos de JMnedict: surname, station, place, person…</param>
/// <param name="Translation">Transcripción del nombre.</param>
public sealed record NameEntry(
    int Id, IReadOnlyList<string> Kanji, IReadOnlyList<ReadingForm> Readings, IReadOnlySet<string> Types, string? Translation)
{
    public IEnumerable<string> ReadingsFor(string surface) => Readings
        .Where(r => r.RestrictedTo.Count == 0 || r.RestrictedTo.Contains(surface))
        .Select(r => r.Text);
}

/// <summary>Lee en streaming los XML de EDRDG, comprimidos con gzip o no.</summary>
public static class DictionaryReader
{
    public static IEnumerable<DictionaryEntry> ReadJmdict(string path)
    {
        foreach (var entry in ReadElements(path, "entry"))
        {
            var senses = entry.Elements("sense").ToList();
            yield return new DictionaryEntry(
                (int)entry.Element("ent_seq")!,
                [.. entry.Elements("k_ele").Select(k =>
                    new KanjiForm((string)k.Element("keb")!, Values(k, "ke_inf"), Values(k, "ke_pri")))],
                Readings(entry),
                senses.SelectMany(s => Values(s, "misc")).ToHashSet(),
                [.. senses.Take(1).SelectMany(s => s.Elements("gloss")).Select(g => g.Value)]);
        }
    }

    public static IEnumerable<NameEntry> ReadJmnedict(string path)
    {
        foreach (var entry in ReadElements(path, "entry"))
        {
            var translations = entry.Elements("trans").ToList();
            yield return new NameEntry(
                (int)entry.Element("ent_seq")!,
                [.. entry.Elements("k_ele").Select(k => (string)k.Element("keb")!)],
                Readings(entry),
                translations.SelectMany(t => Values(t, "name_type")).ToHashSet(),
                translations.Select(t => (string?)t.Element("trans_det")).FirstOrDefault());
        }
    }

    /// <summary>Grado de cada kanji en KANJIDIC2: 1–6 primaria, 8 secundaria, 9–10 nombres.</summary>
    public static Dictionary<string, int> ReadKanjiGrades(string path)
    {
        var grades = new Dictionary<string, int>();
        foreach (var character in ReadElements(path, "character"))
        {
            if ((int?)character.Element("misc")?.Element("grade") is { } grade)
            {
                grades[(string)character.Element("literal")!] = grade;
            }
        }

        return grades;
    }

    private static List<ReadingForm> Readings(XElement entry) =>
        [.. entry.Elements("r_ele").Select(r => new ReadingForm(
            (string)r.Element("reb")!, Values(r, "re_inf"), Values(r, "re_pri"),
            Values(r, "re_restr"), r.Element("re_nokanji") is not null))];

    private static HashSet<string> Values(XElement parent, string name) =>
        parent.Elements(name).Select(e => e.Value).ToHashSet();

    private static IEnumerable<XElement> ReadElements(string path, string name)
    {
        using var file = File.OpenRead(path);
        using Stream stream = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? new GZipStream(file, CompressionMode.Decompress)
            : file;

        // Con ExpandCharEntities las etiquetas llegan como «&arch;» y se guarda su código, no su descripción.
        using var reader = new XmlTextReader(stream)
        {
            DtdProcessing = DtdProcessing.Parse,
            EntityHandling = EntityHandling.ExpandCharEntities,
            XmlResolver = null,
            WhitespaceHandling = WhitespaceHandling.None,
        };

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Name == name)
            {
                yield return ReadElement(reader);
            }
        }
    }

    private static XElement ReadElement(XmlTextReader reader)
    {
        var element = new XElement(reader.Name);
        if (reader.IsEmptyElement)
        {
            return element;
        }

        while (reader.Read() && reader.NodeType != XmlNodeType.EndElement)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    element.Add(ReadElement(reader));
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    element.Add(reader.Value);
                    break;
                case XmlNodeType.EntityReference:
                    element.Add(reader.Name);
                    break;
            }
        }

        return element;
    }
}
