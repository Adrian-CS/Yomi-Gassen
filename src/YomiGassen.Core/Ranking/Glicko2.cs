namespace YomiGassen.Core.Ranking;

/// <summary>Puntuación de habilidad de un jugador, en la escala habitual (1500 es la media).</summary>
public sealed record Rating(double Value, double Deviation, double Volatility)
{
    public const double MaxDeviation = 350;

    /// <summary>Parte de la incertidumbre que se recupera al empezar una temporada.</summary>
    private const double SeasonSoftening = 0.25;

    public static readonly Rating Initial = new(1500, MaxDeviation, 0.06);

    /// <summary>
    /// Lo que se muestra: un valor que el jugador supera casi con seguridad. Así nadie lidera la tabla
    /// con unas pocas partidas afortunadas.
    /// </summary>
    public double Visible => Value - (2 * Deviation);

    /// <summary>Conserva la puntuación, pero acerca la desviación a la inicial por cada temporada transcurrida.</summary>
    public Rating CarryOver(int seasons) =>
        this with { Deviation = MaxDeviation - ((MaxDeviation - Deviation) * Math.Pow(1 - SeasonSoftening, seasons)) };
}

/// <summary>Resultado contra un rival: 1 si gana, 0,5 si empata, 0 si pierde.</summary>
public readonly record struct Outcome(Rating Opponent, double Score);

/// <summary>
/// Glicko-2 según Mark Glickman, «Example of the Glicko-2 system». Los nombres de las variables siguen el artículo.
/// </summary>
public static class Glicko2
{
    private const double Scale = 173.7178;
    private const double Tau = 0.5;
    private const double Epsilon = 0.000001;

    public static Rating Update(Rating player, IReadOnlyCollection<Outcome> outcomes)
    {
        var phi = player.Deviation / Scale;
        if (outcomes.Count == 0)
        {
            return player with { Deviation = ToDeviation(Math.Sqrt((phi * phi) + (player.Volatility * player.Volatility))) };
        }

        var mu = (player.Value - Rating.Initial.Value) / Scale;
        double inverseV = 0, improvement = 0;
        foreach (var (opponent, score) in outcomes)
        {
            var phiJ = opponent.Deviation / Scale;
            var g = 1 / Math.Sqrt(1 + (3 * phiJ * phiJ / (Math.PI * Math.PI)));
            var expected = 1 / (1 + Math.Exp(-g * (mu - ((opponent.Value - Rating.Initial.Value) / Scale))));
            inverseV += g * g * expected * (1 - expected);
            improvement += g * (score - expected);
        }

        var v = 1 / inverseV;
        var sigma = NewVolatility(player.Volatility, phi, v, delta: v * improvement);
        var phiStar = Math.Sqrt((phi * phi) + (sigma * sigma));
        var newPhi = 1 / Math.Sqrt((1 / (phiStar * phiStar)) + inverseV);
        var newMu = mu + (newPhi * newPhi * improvement);
        return new((newMu * Scale) + Rating.Initial.Value, ToDeviation(newPhi), sigma);
    }

    /// <summary>
    /// Partida de varios jugadores: cada uno se enfrenta a todos los demás según su puesto, y todos se
    /// actualizan a la vez con las puntuaciones de antes de la partida.
    /// </summary>
    public static IReadOnlyList<Rating> UpdateMatch(IReadOnlyList<(Rating Rating, int Rank)> players) =>
        [.. players.Select((player, i) => Update(player.Rating,
            [.. players.Where((_, j) => j != i).Select(rival => new Outcome(
                rival.Rating, player.Rank < rival.Rank ? 1 : player.Rank == rival.Rank ? 0.5 : 0))]))];

    private static double ToDeviation(double phi) => Math.Min(phi * Scale, Rating.MaxDeviation);

    /// <summary>Paso 5 del artículo: método de Illinois para hallar la nueva volatilidad.</summary>
    private static double NewVolatility(double sigma, double phi, double v, double delta)
    {
        var a = Math.Log(sigma * sigma);
        double F(double x)
        {
            var ex = Math.Exp(x);
            var d = (phi * phi) + v + ex;
            return (ex * ((delta * delta) - d) / (2 * d * d)) - ((x - a) / (Tau * Tau));
        }

        var upper = a;
        double lower;
        if (delta * delta > (phi * phi) + v)
        {
            lower = Math.Log((delta * delta) - (phi * phi) - v);
        }
        else
        {
            var k = 1;
            while (F(a - (k * Tau)) < 0)
            {
                k++;
            }

            lower = a - (k * Tau);
        }

        double fUpper = F(upper), fLower = F(lower);
        while (Math.Abs(lower - upper) > Epsilon)
        {
            var c = upper + ((upper - lower) * fUpper / (fLower - fUpper));
            var fC = F(c);
            if (fC * fLower <= 0)
            {
                upper = lower;
                fUpper = fLower;
            }
            else
            {
                fUpper /= 2;
            }

            lower = c;
            fLower = fC;
        }

        return Math.Exp(upper / 2);
    }
}
