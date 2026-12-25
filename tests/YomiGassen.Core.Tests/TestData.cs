using YomiGassen.Core.Words;

namespace YomiGassen.Core.Tests;

internal static class TestData
{
    public static readonly Word Amateur = new(1397270, "素人", ["しろうと"], "amateur", 2);

    /// <summary>Palabras ficticias con escritura y lectura únicas.</summary>
    public static IReadOnlyList<Word> Words(int count, int level = 1) =>
        [.. Enumerable.Range(0, count).Select(i =>
            new Word(i + 1, $"語{i}", [$"ことば{(char)('あ' + (i * 2) + 1)}"], $"word {i}", level))];
}
