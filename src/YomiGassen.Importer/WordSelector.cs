using YomiGassen.Core.Answers;
using YomiGassen.Infrastructure;

namespace YomiGassen.Importer;

/// <summary>Elige qué entradas de JMdict son jugables y les asigna nivel.</summary>
public sealed class WordSelector(KanjiText kanji, IReadOnlySet<string> excluded)
{
    private const int MaxGlosses = 3;

    private static readonly string[] CommonMarks = ["news1", "ichi1", "spec1", "gai1"];
    private static readonly string[] BadKanjiForms = ["iK", "oK", "rK", "sK", "ateji"];
    private static readonly string[] BadReadingForms = ["ik", "ok", "sk"];
    private static readonly string[] BadUsage = ["vulg", "X", "derog", "sens"];

    public IReadOnlyList<WordRow> Select(IEnumerable<DictionaryEntry> entries)
    {
        var words = new Dictionary<string, WordRow>();
        var readingsBySurface = new Dictionary<string, List<string>>();

        foreach (var entry in entries)
        {
            // Las lecturas se reúnen de todas las entradas: 市場 tiene una para いちば y otra para しじょう,
            // y quien juega no puede saber por cuál se le pregunta.
            foreach (var form in entry.Kanji)
            {
                if (!readingsBySurface.TryGetValue(form.Text, out var known))
                {
                    readingsBySurface[form.Text] = known = [];
                }

                known.AddRange(ReadingsFor(entry, form.Text).Select(r => r.Text));
            }

            if (ToWord(entry) is { } word
                && (!words.TryGetValue(word.Surface, out var current) || IsMoreFrequent(word, current)))
            {
                words[word.Surface] = word;
            }
        }

        foreach (var word in words.Values)
        {
            word.Readings = [.. word.Readings
                .Concat(readingsBySurface[word.Surface])
                .DistinctBy(AnswerValidator.Normalize)];
        }

        return [.. words.Values.OrderBy(w => w.Id)];
    }

    private WordRow? ToWord(DictionaryEntry entry)
    {
        if (entry.Misc.Overlaps(BadUsage))
        {
            return null;
        }

        var form = entry.Kanji.FirstOrDefault(k => k.Priority.Overlaps(CommonMarks) && !k.Info.Overlaps(BadKanjiForms));
        if (form is null || excluded.Contains(form.Text) || !kanji.IsPlayable(form.Text))
        {
            return null;
        }

        var readings = ReadingsFor(entry, form.Text)
            .OrderByDescending(r => r.Priority.Overlaps(CommonMarks))
            .ToList();
        if (readings.Count == 0 || !readings[0].Priority.Overlaps(CommonMarks))
        {
            return null;
        }

        var frequency = FrequencyOf(form.Priority);
        return new WordRow
        {
            Id = entry.Id,
            Surface = form.Text,
            Readings = [.. readings.Select(r => r.Text)],
            MeaningEn = entry.Glosses.Count == 0 ? null : string.Join("; ", entry.Glosses.Take(MaxGlosses)),
            Level = kanji.LevelOf(form.Text, frequency switch
            {
                <= 12 => -1,
                null or > 36 => 1,
                _ => 0,
            }),
            Frequency = frequency,
        };
    }

    private static IEnumerable<ReadingForm> ReadingsFor(DictionaryEntry entry, string surface) =>
        entry.Readings.Where(r =>
            !r.NoKanji
            && !r.Info.Overlaps(BadReadingForms)
            && (r.RestrictedTo.Count == 0 || r.RestrictedTo.Contains(surface)));

    private static bool IsMoreFrequent(WordRow candidate, WordRow current) =>
        (candidate.Frequency ?? int.MaxValue) < (current.Frequency ?? int.MaxValue);

    private static int? FrequencyOf(IReadOnlySet<string> priority)
    {
        var mark = priority.FirstOrDefault(p => p.StartsWith("nf", StringComparison.Ordinal));
        return mark is null ? null : int.Parse(mark.AsSpan(2), System.Globalization.CultureInfo.InvariantCulture);
    }
}
