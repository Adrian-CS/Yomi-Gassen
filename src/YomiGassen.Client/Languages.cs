using System.Globalization;

namespace YomiGassen.Client;

public static class Languages
{
    public const string StorageKey = "yomi.language";

    public static readonly IReadOnlyList<(string Code, string Name)> All =
        [("es", "Español"), ("en", "English"), ("ja", "日本語")];

    /// <summary>El idioma guardado, si es válido; si no, el del navegador; y si no lo tenemos, inglés.</summary>
    public static CultureInfo Resolve(string? stored, CultureInfo browser)
    {
        var code = new[] { stored, browser.TwoLetterISOLanguageName }.FirstOrDefault(c => All.Any(l => l.Code == c));
        return CultureInfo.GetCultureInfo(code ?? "en");
    }
}
