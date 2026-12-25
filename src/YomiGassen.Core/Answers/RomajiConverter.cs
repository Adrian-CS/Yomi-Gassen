using System.Collections.Frozen;
using System.Text;

namespace YomiGassen.Core.Answers;

/// <summary>
/// Convierte rōmaji (Hepburn, Kunrei y las grafías habituales de los IME) a hiragana.
/// Nunca falla: lo que no reconoce se deja tal cual.
/// </summary>
public static class RomajiConverter
{
    private const int MaxSyllableLength = 4;

    private static readonly FrozenDictionary<string, string> Table = BuildTable();

    /// <param name="input">Texto en minúsculas o mayúsculas; el kana ya escrito se conserva.</param>
    /// <param name="isFinal">
    /// <c>true</c> al enviar: una «n» final se convierte en ん. <c>false</c> mientras se escribe:
    /// se deja pendiente, porque puede ser el principio de «na».
    /// </param>
    public static string ToHiragana(string input, bool isFinal = true)
    {
        var text = input.ToLowerInvariant();
        var output = new StringBuilder(text.Length);
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (c == 'n' && TryConvertSyllabicN(text, i, isFinal, out var consumed))
            {
                output.Append('ん');
                i += consumed;
                continue;
            }

            if (IsDoubledConsonant(text, i))
            {
                output.Append('っ');
                i++;
                continue;
            }

            var length = Math.Min(MaxSyllableLength, text.Length - i);
            string? kana = null;
            while (length > 0 && !Table.TryGetValue(text.Substring(i, length), out kana))
            {
                length--;
            }

            if (kana is null)
            {
                output.Append(c);
                i++;
            }
            else
            {
                output.Append(kana);
                i += length;
            }
        }

        return output.ToString();
    }

    private static bool TryConvertSyllabicN(string text, int i, bool isFinal, out int consumed)
    {
        consumed = 1;
        if (i + 1 >= text.Length)
        {
            return isFinal;
        }

        var next = text[i + 1];
        if (next is '\'' or '’')
        {
            consumed = 2;
            return true;
        }

        if (next == 'n')
        {
            // «konna» → こんな: la segunda n abre sílaba. En «honn», «hannda» o «konnna», «nn» es un solo ん.
            var opensSyllable = i + 2 < text.Length && (IsVowel(text[i + 2]) || text[i + 2] == 'y');
            consumed = opensSyllable ? 1 : 2;
            return true;
        }

        return !IsVowel(next) && next != 'y';
    }

    private static bool IsDoubledConsonant(string text, int i)
    {
        if (i + 1 >= text.Length || text[i] is < 'a' or > 'z' || IsVowel(text[i]) || text[i] == 'n')
        {
            return false;
        }

        return text[i] == text[i + 1]
            || (text[i] == 't' && text[i + 1] == 'c' && i + 2 < text.Length && text[i + 2] == 'h');
    }

    private static bool IsVowel(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';

    private static FrozenDictionary<string, string> BuildTable()
    {
        var table = new Dictionary<string, string>();

        void Row(string consonant, string kana)
        {
            var syllables = kana.Split(' ');
            for (var v = 0; v < 5; v++)
            {
                if (syllables[v] != "-")
                {
                    table[consonant + "aiueo"[v]] = syllables[v];
                }
            }
        }

        Row("", "あ い う え お");
        Row("k", "か き く け こ");
        Row("s", "さ し す せ そ");
        Row("t", "た ち つ て と");
        Row("n", "な に ぬ ね の");
        Row("h", "は ひ ふ へ ほ");
        Row("m", "ま み む め も");
        Row("y", "や - ゆ いぇ よ");
        Row("r", "ら り る れ ろ");
        Row("w", "わ うぃ - うぇ を");
        Row("g", "が ぎ ぐ げ ご");
        Row("z", "ざ じ ず ぜ ぞ");
        Row("d", "だ ぢ づ で ど");
        Row("b", "ば び ぶ べ ぼ");
        Row("p", "ぱ ぴ ぷ ぺ ぽ");
        Row("v", "ゔぁ ゔぃ ゔ ゔぇ ゔぉ");
        Row("f", "ふぁ ふぃ ふ ふぇ ふぉ");
        Row("j", "じゃ じ じゅ じぇ じょ");
        Row("sh", "しゃ し しゅ しぇ しょ");
        Row("ch", "ちゃ ち ちゅ ちぇ ちょ");
        Row("ts", "つぁ つぃ つ つぇ つぉ");
        Row("th", "てゃ てぃ てゅ てぇ てょ");
        Row("dh", "でゃ でぃ でゅ でぇ でょ");
        Row("x", "ぁ ぃ ぅ ぇ ぉ");
        Row("l", "ぁ ぃ ぅ ぇ ぉ");
        Row("xy", "ゃ - ゅ - ょ");
        Row("ly", "ゃ - ゅ - ょ");

        foreach (var (consonant, kana) in new[]
        {
            ("k", "き"), ("s", "し"), ("t", "ち"), ("n", "に"), ("h", "ひ"), ("m", "み"), ("r", "り"),
            ("g", "ぎ"), ("z", "じ"), ("j", "じ"), ("d", "ぢ"), ("b", "び"), ("p", "ぴ"), ("c", "ち"),
        })
        {
            Row(consonant + "y", $"{kana}ゃ {kana}ぃ {kana}ゅ {kana}ぇ {kana}ょ");
        }

        table["xtu"] = table["xtsu"] = table["ltu"] = table["ltsu"] = "っ";
        table["-"] = "ー";

        return table.ToFrozenDictionary();
    }
}
