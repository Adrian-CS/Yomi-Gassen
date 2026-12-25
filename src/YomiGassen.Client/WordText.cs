namespace YomiGassen.Client;

public static class WordText
{
    private const int Shown = 3;

    /// <summary>Las lecturas principales; hay apellidos con más de diez.</summary>
    public static string Readings(IReadOnlyCollection<string> readings) =>
        string.Join("・", readings.Take(Shown)) + (readings.Count > Shown ? "…" : "");
}
