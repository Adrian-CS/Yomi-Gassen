namespace YomiGassen.E2E.Tests;

/// <summary>Estos tests necesitan el juego en marcha (docker compose up); su dirección va en YOMI_E2E_URL.</summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public static readonly string? BaseUrl = Environment.GetEnvironmentVariable("YOMI_E2E_URL");

    public E2EFactAttribute()
    {
        if (string.IsNullOrEmpty(BaseUrl))
        {
            Skip = "Falta YOMI_E2E_URL con la dirección del juego.";
        }
    }
}
