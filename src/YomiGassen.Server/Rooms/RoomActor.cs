using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;
using YomiGassen.Server.Persistence;

namespace YomiGassen.Server.Rooms;

/// <summary>
/// Dueño de una sala: procesa sus mensajes de uno en uno, incluidos los del reloj, y difunde lo ocurrido.
/// Fuera de su bucle nadie toca la <see cref="Room"/>, así que no hacen falta bloqueos.
/// </summary>
public sealed class RoomActor
{
    private sealed record Message(Action Run, Action Complete, Action Abandon);

    private static readonly Message TickMessage = new(() => { }, () => { }, () => { });

    private readonly Channel<Message> _inbox =
        Channel.CreateUnbounded<Message>(new UnboundedChannelOptions { SingleReader = true });

    private readonly Room _room;
    private readonly GameSession _session;
    private readonly ulong _seed;
    private readonly IHubContext<GameHub, IGameClient> _hub;
    private readonly MatchSaver _saver;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    /// <summary>Conexión actual de cada jugador; un jugador solo tiene una.</summary>
    private readonly Dictionary<Guid, string> _connections = [];
    private readonly List<string> _awaitingSnapshot = [];

    private RoomView _lastView;
    private Guid _matchId;
    private IReadOnlyList<Participant> _participants = [];
    private int _publishedEvents;
    private RoundView? _round;
    private readonly List<SolveView> _solves = [];
    private RoundResult? _result;
    private GameResult? _game;

    public RoomActor(
        string code, Room room, ulong seed, IHubContext<GameHub, IGameClient> hub, MatchSaver saver,
        TimeProvider time, ILogger logger)
    {
        Code = code;
        _room = room;
        _seed = seed;
        _session = new GameSession(room, time, seed);
        _hub = hub;
        _saver = saver;
        _time = time;
        _logger = logger;
        _lastView = BuildView();
        if (room.State != RoomState.Waiting)
        {
            PrepareMatch(); // las clasificatorias nacen empezadas
        }
    }

    public string Code { get; }

    private IGameClient Everyone => _hub.Clients.Group(Code);

    /// <summary>Entra en la sala, o recupera el sitio si el jugador ya estaba, y le envía el estado completo.</summary>
    public Task<RoomError> JoinAsync(Guid playerId, string displayName, string connectionId) => AskAsync(() =>
    {
        var error = _room.Players.Any(p => p.Id == playerId)
            ? _room.Reconnect(playerId)
            : _room.Join(playerId, displayName);
        if (error == RoomError.None)
        {
            Bind(playerId, connectionId);
        }

        return error;
    });

    /// <summary>Salida voluntaria. En plena partida equivale a desconectarse: conserva el sitio unos segundos.</summary>
    public Task LeaveAsync(Guid playerId, string connectionId) => AskAsync(() =>
    {
        if (!Unbind(playerId, connectionId))
        {
            return RoomError.None;
        }

        Send(_hub.Groups.RemoveFromGroupAsync(connectionId, Code));
        return _room.Leave(playerId) == RoomError.WrongState ? _room.Disconnect(playerId) : RoomError.None;
    });

    public Task ConnectionLostAsync(Guid playerId, string connectionId) => AskAsync(() =>
        Unbind(playerId, connectionId) ? _room.Disconnect(playerId) : RoomError.None);

    public Task<RoomError> CommandAsync(Func<Room, RoomError> command) => AskAsync(() => command(_room));

    /// <returns>Los ajustes con los que elegir palabras, o el motivo por el que no se puede empezar.</returns>
    public Task<(RoomError Error, RoomSettings? Settings)> PrepareStartAsync(Guid playerId) => AskAsync(
        () => _room.State != RoomState.Waiting ? (RoomError.WrongState, null)
            : playerId != _room.HostId ? (RoomError.NotHost, null)
            : (RoomError.None, (RoomSettings?)_room.Settings),
        whenClosed: (RoomError.RoomNotFound, null));

    public Task<RoomError> StartAsync(Guid playerId, RoomSettings settings, IReadOnlyList<Word> words) => AskAsync(() =>
    {
        // Las palabras se eligen fuera del actor: si entretanto cambiaron los ajustes, ya no sirven.
        var error = _room.Settings == settings ? _room.Start(playerId, words) : RoomError.InvalidWords;
        if (error == RoomError.None)
        {
            PrepareMatch();
        }

        return error;
    });

    public Task<AnswerOutcome> AnswerAsync(Guid playerId, string connectionId, int roundId, string answer) => AskAsync(
        () => IsBound(playerId, connectionId) ? _room.SubmitAnswer(playerId, roundId, answer) : AnswerOutcome.Rejected,
        whenClosed: AnswerOutcome.Rejected);

    /// <summary>Bucle de la sala; termina cuando se cierra.</summary>
    public async Task RunAsync()
    {
        await using var timer = _time.CreateTimer(
            _ => _inbox.Writer.TryWrite(TickMessage), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        try
        {
            Schedule(timer);
            await foreach (var message in _inbox.Reader.ReadAllAsync())
            {
                message.Run();
                _session.Advance();
                Publish();
                message.Complete();
                if (_room.State == RoomState.Closed)
                {
                    break;
                }

                Schedule(timer);
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "La sala {Code} se cierra por un error", Code);
        }

        _inbox.Writer.TryComplete();
        while (_inbox.Reader.TryRead(out var pending))
        {
            pending.Abandon();
        }

        Send(Everyone.RoomClosed());
    }

    private void PrepareMatch()
    {
        _matchId = Guid.NewGuid();
        _participants = [.. _room.Players.Select(p => new Participant(p.Id, p.DisplayName, p.IsBot))];
        _publishedEvents = 0;
        _round = null;
        _solves.Clear();
        _result = null;
        _game = null;
    }

    private void OnRated(Guid matchId, IReadOnlyList<RatingChange> ratings) => _ = AskAsync(() =>
    {
        if (_game?.MatchId == matchId)
        {
            _game = _game with { Ratings = ratings };
            Send(Everyone.GameEnded(_game));
        }

        return RoomError.None;
    });

    private Task<RoomError> AskAsync(Func<RoomError> action) => AskAsync(action, RoomError.RoomNotFound);

    private Task<T> AskAsync<T>(Func<T> action, T whenClosed)
    {
        var reply = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = whenClosed;

        // La respuesta sale después de difundir los eventos que provoca.
        var message = new Message(() => result = action(), () => reply.TrySetResult(result), () => reply.TrySetResult(whenClosed));
        if (!_inbox.Writer.TryWrite(message))
        {
            reply.TrySetResult(whenClosed);
        }

        return reply.Task;
    }

    private void Schedule(ITimer timer)
    {
        if (_session.NextDue is { } due)
        {
            // Hacia arriba: si el temporizador salta antes de tiempo, no habría nada que hacer.
            var wait = Math.Max(0, Math.Ceiling((due - _time.GetUtcNow()).TotalMilliseconds));
            timer.Change(TimeSpan.FromMilliseconds(wait), Timeout.InfiniteTimeSpan);
        }
    }

    private bool IsBound(Guid playerId, string connectionId) =>
        _connections.TryGetValue(playerId, out var current) && current == connectionId;

    private void Bind(Guid playerId, string connectionId)
    {
        if (_connections.TryGetValue(playerId, out var previous) && previous != connectionId)
        {
            Send(_hub.Groups.RemoveFromGroupAsync(previous, Code));
            Send(_hub.Clients.Client(previous).Replaced());
        }

        _connections[playerId] = connectionId;
        _awaitingSnapshot.Add(connectionId);
    }

    /// <returns><c>false</c> si el jugador ya está en la sala con otra conexión más reciente.</returns>
    private bool Unbind(Guid playerId, string connectionId) =>
        IsBound(playerId, connectionId) && _connections.Remove(playerId);

    private void Publish()
    {
        for (; _publishedEvents < _room.Events.Count; _publishedEvents++)
        {
            Publish(_room.Events[_publishedEvents]);
        }

        var view = BuildView();
        if (view != _lastView)
        {
            _lastView = view;
            Send(Everyone.RoomUpdated(view));
        }

        foreach (var connectionId in _awaitingSnapshot)
        {
            Send(_hub.Groups.AddToGroupAsync(connectionId, Code));
            Send(_hub.Clients.Client(connectionId).Snapshot(BuildSnapshot()));
        }

        _awaitingSnapshot.Clear();
    }

    private void Publish(RoomEvent roomEvent)
    {
        switch (roomEvent)
        {
            case CountdownStarted e:
                Send(Everyone.CountdownStarted(e.RoundStartsAt.ToUnixTimeMilliseconds()));
                break;
            case RoundStarted e:
                _solves.Clear();
                _result = null;
                _round = new(e.RoundId, e.RoundNumber, e.Surface, e.Level, e.Deadline.ToUnixTimeMilliseconds());
                Send(Everyone.RoundStarted(_round));
                break;
            case PlayerSolved e:
                var solve = new SolveView(e.RoundId, e.PlayerId, e.Order, e.Points);
                _solves.Add(solve);
                Send(Everyone.PlayerSolved(solve));
                break;
            case RoundEnded e:
                _result = new(e.RoundId, e.Readings, e.MeaningEn, e.Standings);
                Send(Everyone.RoundEnded(_result));
                break;
            case GameEnded e:
                _game = new(_matchId, e.Standings);
                var matchId = _matchId;
                _saver.Enqueue(
                    new(matchId, _room.IsRanked, _room.Settings, _seed, _room.MatchStartedAt, _participants, [.. _room.Events]),
                    onRated: ratings => OnRated(matchId, ratings));
                Send(Everyone.GameEnded(_game));
                break;
        }
    }

    private RoomView BuildView() => new(
        Code, _room.State, _room.Settings, _room.HostId,
        [.. _room.Players.Select(p => new PlayerView(p.Id, p.DisplayName, p.Bot, p.IsReady, p.IsActive, p.Score, p.Lives))],
        _room.IsRanked);

    private RoomSnapshot BuildSnapshot()
    {
        var showsRound = _room.State is RoomState.Round or RoomState.RoundEnd;
        return new(
            _lastView,
            _room.PhaseEndsAt.ToUnixTimeMilliseconds(),
            showsRound ? _round : null,
            showsRound ? [.. _solves] : [],
            _room.State == RoomState.RoundEnd ? _result : null,
            _room.State == RoomState.Finished ? _game : null);
    }

    /// <summary>
    /// No espera al envío: un cliente lento no debe frenar a la sala. SignalR conserva el orden por conexión.
    /// </summary>
    private void Send(Task sending)
    {
        if (!sending.IsCompletedSuccessfully)
        {
            _ = sending.ContinueWith(
                t => _logger.LogDebug(t.Exception, "Envío fallido en la sala {Code}", Code),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
    }
}
