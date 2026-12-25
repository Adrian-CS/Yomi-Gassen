namespace YomiGassen.Client.Game;

/// <summary>Estima el desfase con el reloj del servidor. Solo sirve para dibujar; puntúa el del servidor.</summary>
public static class ClockSync
{
    private const int Samples = 5;

    /// <returns>Milisegundos que hay que sumar a la hora local.</returns>
    public static async Task<long> MeasureAsync(Func<Task<long>> getServerTime, TimeProvider time)
    {
        var (offset, fastest) = (0L, TimeSpan.MaxValue);
        for (var i = 0; i < Samples; i++)
        {
            var sentAt = time.GetTimestamp();
            var server = await getServerTime();
            var roundTrip = time.GetElapsedTime(sentAt);

            // El viaje más rápido es el menos afectado por esperas: la respuesta salió hacia la mitad.
            if (roundTrip < fastest)
            {
                fastest = roundTrip;
                offset = server - (time.GetUtcNow() - (roundTrip / 2)).ToUnixTimeMilliseconds();
            }
        }

        return offset;
    }
}
