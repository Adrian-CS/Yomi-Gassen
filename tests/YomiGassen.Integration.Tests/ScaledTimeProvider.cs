namespace YomiGassen.Integration.Tests;

/// <summary>Reloj real acelerado: las partidas de los tests siguen su curso normal, pero duran segundos.</summary>
internal sealed class ScaledTimeProvider(double factor) : TimeProvider
{
    private readonly DateTimeOffset _startedAt = System.GetUtcNow();
    private readonly long _startedTimestamp = System.GetTimestamp();

    public override DateTimeOffset GetUtcNow() => _startedAt + (System.GetElapsedTime(_startedTimestamp) * factor);

    public override long GetTimestamp() =>
        _startedTimestamp + (long)((System.GetTimestamp() - _startedTimestamp) * factor);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        new ScaledTimer(System.CreateTimer(callback, state, Scale(dueTime, factor), Scale(period, factor)), factor);

    private static TimeSpan Scale(TimeSpan time, double factor) =>
        time == Timeout.InfiniteTimeSpan ? time : time / factor;

    private sealed class ScaledTimer(ITimer inner, double factor) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(Scale(dueTime, factor), Scale(period, factor));
        public void Dispose() => inner.Dispose();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
