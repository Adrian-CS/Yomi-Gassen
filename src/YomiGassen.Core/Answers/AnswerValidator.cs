using System.Text;
using YomiGassen.Core.Words;

namespace YomiGassen.Core.Answers;

/// <summary>Decide si una respuesta coincide con alguna lectura de la palabra.</summary>
public static class AnswerValidator
{
    /// <summary>Ninguna lectura jugable se acerca a este tamaño; más largo se da por fallo sin procesarlo.</summary>
    public const int MaxAnswerLength = 64;

    public static bool IsCorrect(Word word, string? answer)
    {
        if (answer is null || answer.Length > MaxAnswerLength)
        {
            return false;
        }

        var normalized = Normalize(answer);
        return normalized.Length > 0 && word.Readings.Any(reading => Normalize(reading) == normalized);
    }

    /// <summary>Quita espacios, unifica anchos, pasa el katakana a hiragana y convierte el rōmaji.</summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            // EnumerateRunes sustituye los surrogates sueltos, que harían fallar a string.Normalize.
            if (!Rune.IsWhiteSpace(rune) && rune.Value != '・')
            {
                builder.Append(rune.ToString());
            }
        }

        var unified = builder.ToString().Normalize(NormalizationForm.FormKC);
        return RomajiConverter.ToHiragana(KatakanaToHiragana(unified));
    }

    public static string KatakanaToHiragana(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c;
            }
        });
}
