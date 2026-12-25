using System.Globalization;

namespace YomiGassen.Client;

public static class Signed
{
    /// <summary>Con signo siempre, y el menos tipográfico, del mismo ancho que el más.</summary>
    public static string Format(int value) => value.ToString("+0;−0;±0", CultureInfo.InvariantCulture);
}
