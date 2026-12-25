namespace YomiGassen.Client.Input;

public enum FlickDirection
{
    Tap,
    Left,
    Up,
    Right,
    Down,
}

/// <summary>
/// Teclado フリック de 12 teclas, con la disposición y los ciclos de 小゛゜ del iPhone. Portado de Flick Renshu.
/// </summary>
public static class FlickKeys
{
    /// <summary>Tecla 小゛゜: no escribe, modifica la kana anterior.</summary>
    public const string Modifier = "小゛゜";

    /// <summary>Distancia en píxeles a partir de la cual un toque cuenta como deslizamiento.</summary>
    private const double FlickThreshold = 18;

    /// <summary>Filas del teclado. Cada tecla: toque, izquierda, arriba, derecha y abajo (espacio = nada).</summary>
    public static readonly IReadOnlyList<IReadOnlyList<string>> Rows =
    [
        ["あいうえお", "かきくけこ", "さしすせそ"],
        ["たちつてと", "なにぬねの", "はひふへほ"],
        ["まみむめも", "や ゆ よ", "らりるれろ"],
        [Modifier, "わをんー ", "     "],
    ];

    private static readonly string[] ModifierCycles =
    [
        "あぁ", "いぃ", "うぅゔ", "えぇ", "おぉ", "やゃ", "ゆゅ", "よょ", "わゎ",
        "かが", "きぎ", "くぐ", "けげ", "こご", "さざ", "しじ", "すず", "せぜ", "そぞ",
        "ただ", "ちぢ", "つっづ", "てで", "とど",
        "はばぱ", "ひびぴ", "ふぶぷ", "へべぺ", "ほぼぽ",
    ];

    private static readonly Dictionary<char, char> NextInCycle = ModifierCycles
        .SelectMany(cycle => cycle.Select((kana, i) => (kana, next: cycle[(i + 1) % cycle.Length])))
        .ToDictionary(p => p.kana, p => p.next);

    public static char? KanaFor(string key, FlickDirection direction) =>
        key[(int)direction] is var kana && kana != ' ' ? kana : null;

    /// <summary>Dirección del gesto; en pantalla, y crece hacia abajo. Manda el eje dominante.</summary>
    public static FlickDirection Classify(double dx, double dy)
    {
        if (Math.Sqrt((dx * dx) + (dy * dy)) < FlickThreshold)
        {
            return FlickDirection.Tap;
        }

        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            return dx < 0 ? FlickDirection.Left : FlickDirection.Right;
        }

        return dy < 0 ? FlickDirection.Up : FlickDirection.Down;
    }

    /// <summary>Pasa la última kana a la siguiente de su ciclo: つ → っ → づ → つ.</summary>
    public static string ApplyModifier(string text) =>
        text.Length > 0 && NextInCycle.TryGetValue(text[^1], out var next) ? text[..^1] + next : text;
}
