using System.Collections.Concurrent;

namespace YomiGassen.LoadTests;

/// <summary>Latencias en milisegundos y contadores de una prueba.</summary>
internal sealed class Metrics
{
    /// <summary>De enviar una respuesta a saber si es correcta.</summary>
    public ConcurrentBag<double> Answers { get; } = [];

    /// <summary>De enviar un acierto a que lo reciba cada rival.</summary>
    public ConcurrentBag<double> Broadcasts { get; } = [];

    /// <summary>Del instante oficial de inicio de la ronda a que llega la palabra.</summary>
    public ConcurrentBag<double> RoundStarts { get; } = [];
    public ConcurrentBag<string> Errors { get; } = [];

    private int _finished;
    private int _received;

    public int Finished => _finished;
    public int Received => _received;

    public void CountFinished() => Interlocked.Increment(ref _finished);
    public void CountReceived() => Interlocked.Increment(ref _received);

    public static (double P50, double P95, double P99, double Max) Percentiles(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0
            ? default
            : (At(0.50), At(0.95), At(0.99), sorted[^1]);

        double At(double p) => sorted[(int)Math.Ceiling(p * sorted.Length) - 1];
    }
}
