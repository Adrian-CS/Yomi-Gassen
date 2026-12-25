namespace YomiGassen.Importer;

/// <summary>Lista manual de palabras que no deben salir en el juego (excluded-words.txt).</summary>
public static class ExclusionList
{
    public static IReadOnlySet<string> Load()
    {
        using var stream = typeof(ExclusionList).Assembly.GetManifestResourceStream("excluded-words.txt")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static IReadOnlySet<string> Parse(string text) =>
        text.Split('\n')
            .Select(line => line.Split('#')[0].Trim())
            .Where(line => line.Length > 0)
            .ToHashSet();
}
