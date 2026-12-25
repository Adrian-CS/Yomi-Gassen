using System.Threading.Channels;
using YomiGassen.Infrastructure;

namespace YomiGassen.Server.Persistence;

/// <summary>
/// Guarda las partidas en segundo plano, para que una base de datos lenta no detenga las salas.
/// Al apagar el servidor termina de guardar las pendientes.
/// </summary>
public sealed class MatchSaver(IServiceScopeFactory scopes, ILogger<MatchSaver> logger) : BackgroundService
{
    private const int MaxAttempts = 5;
    private readonly Channel<FinishedMatch> _queue = Channel.CreateUnbounded<FinishedMatch>();

    public void Enqueue(FinishedMatch match)
    {
        if (!_queue.Writer.TryWrite(match))
        {
            logger.LogError("La partida {MatchId} terminó con el servidor apagándose y no se guarda", match.Id);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Writer.TryComplete();
        if (ExecuteTask is { } running)
        {
            await running.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var match in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            await SaveWithRetriesAsync(match, stoppingToken);
        }
    }

    private async Task SaveWithRetriesAsync(FinishedMatch match, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<YomiDbContext>();
                await MatchStore.SaveAsync(db, match.ToRow(), match.ToPlayerRows(), ct);
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                if (attempt == MaxAttempts)
                {
                    logger.LogError(e, "No se ha podido guardar la partida {MatchId}", match.Id);
                    return;
                }

                logger.LogWarning(e, "Reintentando guardar la partida {MatchId}", match.Id);
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)), ct);
            }
        }
    }
}
