using YomiGassen.Infrastructure;

namespace YomiGassen.Server.Persistence;

/// <summary>
/// Refresca la clasificación como mucho una vez por minuto, y solo si alguna puntuación ha cambiado: así una
/// base de datos que se duerme sin uso puede hacerlo.
/// </summary>
public sealed class LeaderboardRefresher(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<LeaderboardRefresher> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>Al arrancar se refresca siempre, por si el servidor anterior se apagó antes de hacerlo.</summary>
    private volatile bool _outdated = true;

    public void MarkOutdated() => _outdated = true;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            if (!_outdated)
            {
                continue;
            }

            _outdated = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await RankingQueries.RefreshLeaderboardAsync(
                    scope.ServiceProvider.GetRequiredService<YomiDbContext>(), stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _outdated = true;
                logger.LogWarning(e, "No se ha podido refrescar la clasificación");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
