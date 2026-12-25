using System.Text;
using YomiGassen.Core.Words;

namespace YomiGassen.Importer;

/// <summary>Criterios comunes a palabras y nombres, a partir del grado escolar de sus kanji.</summary>
public sealed class KanjiText(IReadOnlyDictionary<string, int> grades)
{
    public const int MaxLength = 6;

    public bool IsPlayable(string surface)
    {
        var runes = surface.EnumerateRunes().ToList();
        if (runes.Count > MaxLength || !runes.Exists(IsKanji) || !runes.TrueForAll(r => IsKanji(r) || IsKana(r)))
        {
            return false;
        }

        // Un solo kanji de primer curso (山, 犬, 一) da la lectura sin pensar.
        return runes.Count > 1 || GradeOf(runes[0]) != 1;
    }

    /// <summary>Nivel según el kanji más difícil, corregido con lo conocida que sea la palabra.</summary>
    /// <param name="adjustment">−1 si es muy conocida, 1 si lo es poco.</param>
    public short LevelOf(string surface, int adjustment)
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
        return (short)Math.Clamp(level + adjustment, Word.MinLevel, Word.MaxLevel);
    }

    /// <returns>0 para 々, que repite el kanji anterior; <c>null</c> si KANJIDIC no le da grado.</returns>
    private int? GradeOf(Rune kanji) =>
        kanji.Value == '々' ? 0 : grades.TryGetValue(kanji.ToString(), out var grade) ? grade : null;

    private static bool IsKana(Rune r) => r.Value is >= 'ぁ' and <= 'ゖ' or >= 'ァ' and <= 'ヺ' or 'ー';

    private static bool IsKanji(Rune r) =>
        r.Value is '々' or >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF or >= 0x20000 and <= 0x3FFFF;
}
