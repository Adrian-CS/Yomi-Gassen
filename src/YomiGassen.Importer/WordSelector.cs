using System.Text;
using YomiGassen.Core.Answers;
using YomiGassen.Core.Words;
using YomiGassen.Infrastructure;

namespace YomiGassen.Importer;

/// <summary>Elige qué entradas de JMdict son jugables y les asigna nivel.</summary>
public sealed class WordSelector(IReadOnlyDictionary<string, int> kanjiGrades, IReadOnlySet<string> excluded)
{
    public const int MaxLength = 6;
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
        if (form is null || excluded.Contains(form.Text) || !IsPlayable(form.Text))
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
            Level = (short)LevelOf(form.Text, frequency),
            Frequency = frequency,
        };
    }

    private bool IsPlayable(string surface)
    {
        var runes = surface.EnumerateRunes().ToList();
        if (runes.Count > MaxLength || !runes.Exists(IsKanji) || !runes.TrueForAll(r => IsKanji(r) || IsKana(r)))
        {
            return false;
        }

        // Un solo kanji de primer curso (山, 犬, 一) da la lectura sin pensar.
        return runes.Count > 1 || GradeOf(runes[0]) != 1;
    }

    /// <summary>Parte del kanji más difícil y corrige un nivel según lo frecuente que sea la palabra.</summary>
    private int LevelOf(string surface, int? frequency)
    {
        var level = surface.EnumerateRunes().Where(IsKanji).Max(r => GradeOf(r) switch
        {
            0 or 1 or 2 => 1,
            3 => 2,
            4 => 3,
            5 or 6 => 4,
            8 => 5,
            _ => 6,
        });

        level += frequency switch
        {
            <= 12 => -1,
            null or > 36 => 1,
            _ => 0,
        };

        return Math.Clamp(level, Word.MinLevel, Word.MaxLevel);
    }

    /// <returns>0 para 々, que repite el kanji anterior; <c>null</c> si KANJIDIC no le da grado.</returns>
    private int? GradeOf(Rune kanji) =>
        kanji.Value == '々' ? 0 : kanjiGrades.TryGetValue(kanji.ToString(), out var grade) ? grade : null;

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

    private static bool IsKana(Rune r) => r.Value is >= 'ぁ' and <= 'ゖ' or >= 'ァ' and <= 'ヺ' or 'ー';

    private static bool IsKanji(Rune r) =>
        r.Value is '々' or >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF or >= 0x20000 and <= 0x3FFFF;
}
