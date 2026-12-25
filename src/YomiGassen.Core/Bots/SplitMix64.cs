namespace YomiGassen.Core.Bots;

/// <summary>
/// Generador SplitMix64. Se usa en lugar de <see cref="Random"/> porque su secuencia no depende de la
/// versión de .NET y permite una secuencia independiente por bot y ronda.
/// </summary>
internal struct SplitMix64
{
    private const ulong Gamma = 0x9E3779B97F4A7C15;
    private ulong _state;

    public SplitMix64(ulong seed, int stream, int substream)
    {
        _state = Mix(Mix(seed + Gamma) ^ (((ulong)(uint)stream << 32) | (uint)substream));
    }

    /// <summary>Uniforme en [0, 1).</summary>
    public double NextDouble()
    {
        _state += Gamma;
        return (Mix(_state) >> 11) * (1.0 / (1UL << 53));
    }

    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }
}
