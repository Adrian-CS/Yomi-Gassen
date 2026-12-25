using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;
using YomiGassen.Core.Ranking;
using YomiGassen.Core.Words;
using YomiGassen.Infrastructure;

namespace YomiGassen.Server.Rooms;

/// <summary>Cola de la partida rápida: cada segundo intenta formar grupos y les abre una sala.</summary>
public sealed class MatchQueue(
    RoomRegistry rooms, IHubContext<GameHub, IGameClient> hub, IServiceScopeFactory scopes,
    TimeProvider time, ILogger<MatchQueue> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly RoomSettings Settings = new();

    private sealed record Entry(QueuedPlayer Player, string Name, string ConnectionId);

    private readonly ConcurrentDictionary<Guid, Entry> _waiting = new();

    /// <summary>Un jugador solo espera una vez: si entra desde otra pestaña, cuenta la última.</summary>
    public void Enter(Guid playerId, string name, double rating, string connectionId)
    {
        var entry = new Entry(new(playerId, rating, time.GetUtcNow()), name, connectionId);
        string? replaced = null;
        _waiting.AddOrUpdate(playerId, entry, (_, previous) =>
        {
            replaced = previous.ConnectionId;
            return entry;
        });
        if (replaced is not null && replaced != connectionId)
        {
            Notify(replaced, client => client.Replaced());
        }
    }

    public void Leave(Guid playerId, string connectionId)
    {
        if (_waiting.TryGetValue(playerId, out var entry) && entry.ConnectionId == connectionId)
        {
            _waiting.TryRemove(new(playerId, entry));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                foreach (var group in Matchmaker.FindGroups(_waiting.Values.Select(e => e.Player), time.GetUtcNow()))
                {
                    await OpenRoomAsync(group, stoppingToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Fallo al emparejar; se reintenta");
            }
        }
    }

    private async Task OpenRoomAsync(IReadOnlyList<QueuedPlayer> group, CancellationToken ct)
    {
        IReadOnlyList<Word> words;
        await using (var scope = scopes.CreateAsyncScope())
        {
            words = await WordPicker.PickAsync(scope.ServiceProvider.GetRequiredService<YomiDbContext>(), Settings, ct);
        }

        if (words.Count < Settings.MaxRounds)
        {
            logger.LogWarning("No hay palabras suficientes para la partida rápida");
            return;
        }

        // Entretanto alguien puede haberse ido: entonces los demás siguen esperando, sin perder su turno.
        var taken = new List<Entry>();
        foreach (var player in group)
        {
            if (_waiting.TryGetValue(player.Id, out var entry) && entry.Player == player
                && _waiting.TryRemove(new(player.Id, entry)))
            {
                taken.Add(entry);
            }
        }

        var room = taken.Count == group.Count
            ? rooms.CreateRanked([.. taken.Select(e => (e.Player.Id, e.Name))], Settings, words)
            : null;
        foreach (var entry in taken)
        {
            if (room is null)
            {
                _waiting.TryAdd(entry.Player.Id, entry);
            }
            else
            {
                Notify(entry.ConnectionId, client => client.MatchFound(room.Code));
            }
        }
    }

    private void Notify(string connectionId, Func<IGameClient, Task> send) =>
        _ = send(hub.Clients.Client(connectionId)).ContinueWith(
            t => logger.LogDebug(t.Exception, "Aviso fallido"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
}
