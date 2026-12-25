using YomiGassen.Core.Answers;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Words;

namespace YomiGassen.Core.Game;

public enum RoomState
{
    Waiting,
    Countdown,
    Round,
    RoundEnd,
    Finished,
    Closed,
}

public enum RoomError
{
    None,
    WrongState,
    NotHost,
    UnknownPlayer,
    AlreadyJoined,
    RoomFull,
    InvalidName,
    InvalidSettings,
    NotEnoughPlayers,
    PlayersNotReady,
    InvalidWords,

    /// <summary>No hay ninguna sala con ese código, o el jugador no está en ella.</summary>
    RoomNotFound,

    /// <summary>El servidor no admite más salas abiertas.</summary>
    ServerFull,
}

public enum AnswerOutcome
{
    Correct,
    Wrong,

    /// <summary>Ya había acertado en esta ronda.</summary>
    AlreadySolved,

    /// <summary>No hay ronda abierta, es de otra ronda, llega tarde o el jugador no participa.</summary>
    Rejected,
}

/// <summary>
/// Máquina de estados de una sala. No es segura entre hilos: quien la use debe procesar los mensajes de
/// uno en uno. Tampoco arranca temporizadores: hay que llamar a <see cref="Tick"/> en <see cref="NextDeadline"/>.
/// </summary>
public sealed class Room
{
    public const int MaxPlayers = 8;
    public const int MinPlayers = 2;
    public const int MaxNameLength = 20;

    public static readonly TimeSpan CountdownTime = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan RankedCountdownTime = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan RoundEndTime = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time;
    private readonly List<Player> _players = [];
    private readonly List<RoomEvent> _events = [];
    private readonly HashSet<Guid> _solved = [];
    private IReadOnlyList<Word> _words = [];
    private DateTimeOffset _lastActivityAt;

    public Room(TimeProvider time, Guid hostId, string hostName, RoomSettings? settings = null)
    {
        settings ??= new RoomSettings();
        if (!settings.IsValid)
        {
            throw new ArgumentException("Ajustes de sala no válidos.", nameof(settings));
        }

        if (!TryCleanName(hostName, out var name))
        {
            throw new ArgumentException("Nombre no válido.", nameof(hostName));
        }

        _time = time;
        Settings = settings;
        HostId = hostId;
        _players.Add(new Player(hostId, name, bot: null));
        _lastActivityAt = Now;
    }

    /// <summary>Sala clasificatoria con los jugadores ya emparejados: no tiene anfitrión y empieza sola.</summary>
    /// <remarks>Los jugadores constan como desconectados hasta que entran; conservan su sitio como en cualquier corte.</remarks>
    public static Room CreateRanked(
        TimeProvider time, IReadOnlyList<(Guid Id, string Name)> players, RoomSettings settings, IReadOnlyList<Word> words)
    {
        var room = new Room(time, players[0].Id, players[0].Name, settings) { IsRanked = true };
        room._players.AddRange(players.Skip(1).Select(p => new Player(p.Id, p.Name, bot: null)));
        room.HostId = Guid.Empty;
        foreach (var player in room._players)
        {
            player.DisconnectedAt = room.Now;
        }

        if (!room.HasValidWords(words))
        {
            throw new ArgumentException("Las palabras no corresponden a los ajustes.", nameof(words));
        }

        room.BeginMatch(words, RankedCountdownTime);
        return room;
    }

    public RoomState State { get; private set; } = RoomState.Waiting;
    public RoomSettings Settings { get; private set; }
    /// <summary>Vacío en las salas clasificatorias.</summary>
    public Guid HostId { get; private set; }
    public bool IsRanked { get; private init; }
    public IReadOnlyList<Player> Players => _players;

    /// <summary>Eventos de la partida actual, en orden.</summary>
    public IReadOnlyList<RoomEvent> Events => _events;

    /// <summary>Identifica la ronda durante toda la vida de la sala, también entre revanchas.</summary>
    public int RoundId { get; private set; }

    /// <summary>De 1 a <see cref="RoomSettings.MaxRounds"/>; 0 antes de la primera ronda.</summary>
    public int RoundNumber { get; private set; }

    public DateTimeOffset MatchStartedAt { get; private set; }
    public DateTimeOffset RoundStartedAt { get; private set; }

    /// <summary>Fin de la cuenta atrás, la ronda o la pausa en curso.</summary>
    public DateTimeOffset PhaseEndsAt { get; private set; }

    public TimeSpan CurrentRoundTime => Settings.RoundTime(RoundNumber);

    /// <summary>Palabra de la ronda en curso, con sus lecturas. No debe salir del servidor.</summary>
    public Word? CurrentWord => State == RoomState.Round ? _words[RoundNumber - 1] : null;

    /// <summary>Próximo instante en el que <see cref="Tick"/> tiene algo que hacer.</summary>
    public DateTimeOffset? NextDeadline
    {
        get
        {
            if (State == RoomState.Closed)
            {
                return null;
            }

            var next = IsIdleState ? _lastActivityAt + IdleTimeout : PhaseEndsAt;
            foreach (var player in _players)
            {
                if (SeatExpiry(player) is { } expiry && expiry < next)
                {
                    next = expiry;
                }
            }

            return next;
        }
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    private bool IsIdleState => State is RoomState.Waiting or RoomState.Finished;

    public static bool IsValidName(string? name) => TryCleanName(name, out _);

    public RoomError Join(Guid playerId, string displayName) => AddPlayer(playerId, displayName, bot: null);

    public RoomError AddBot(Guid requesterId, Guid botId, string displayName, BotDifficulty difficulty)
    {
        var error = CheckHostAction(requesterId, RoomState.Waiting);
        return error != RoomError.None ? error : AddPlayer(botId, displayName, difficulty);
    }

    public RoomError RemoveBot(Guid requesterId, Guid botId)
    {
        var error = CheckHostAction(requesterId, RoomState.Waiting);
        if (error != RoomError.None)
        {
            return error;
        }

        return _players.RemoveAll(p => p.Id == botId && p.IsBot) == 1 ? Touch() : RoomError.UnknownPlayer;
    }

    public RoomError Leave(Guid playerId)
    {
        Tick();
        if (State != RoomState.Waiting)
        {
            return RoomError.WrongState;
        }

        if (Find(playerId) is not { } player)
        {
            return RoomError.UnknownPlayer;
        }

        Remove(player);
        return Touch();
    }

    public RoomError SetReady(Guid playerId, bool ready)
    {
        Tick();
        if (State != RoomState.Waiting)
        {
            return RoomError.WrongState;
        }

        if (Find(playerId) is not { IsBot: false } player)
        {
            return RoomError.UnknownPlayer;
        }

        player.IsReady = ready;
        return Touch();
    }

    public RoomError UpdateSettings(Guid requesterId, RoomSettings settings)
    {
        var error = CheckHostAction(requesterId, RoomState.Waiting);
        if (error != RoomError.None)
        {
            return error;
        }

        if (!settings.IsValid)
        {
            return RoomError.InvalidSettings;
        }

        Settings = settings;
        return Touch();
    }

    /// <param name="words">Una palabra distinta por ronda, ya elegida según <see cref="Settings"/>.</param>
    public RoomError Start(Guid requesterId, IReadOnlyList<Word> words)
    {
        var error = CheckHostAction(requesterId, RoomState.Waiting);
        if (error != RoomError.None)
        {
            return error;
        }

        if (_players.Count < MinPlayers)
        {
            return RoomError.NotEnoughPlayers;
        }

        // Al pulsar «empezar», el anfitrión ya se declara listo.
        if (_players.Any(p => !p.IsActive || (!p.IsReady && p.Id != HostId)))
        {
            return RoomError.PlayersNotReady;
        }

        if (!HasValidWords(words))
        {
            return RoomError.InvalidWords;
        }

        BeginMatch(words, CountdownTime);
        return Touch();
    }

    public AnswerOutcome SubmitAnswer(Guid playerId, int roundId, string answer)
    {
        Tick();
        if (State != RoomState.Round || roundId != RoundId || Find(playerId) is not { IsActive: true, IsAlive: true } player)
        {
            return AnswerOutcome.Rejected;
        }

        if (_solved.Contains(playerId))
        {
            return AnswerOutcome.AlreadySolved;
        }

        var now = Now;
        var word = _words[RoundNumber - 1];
        var correct = AnswerValidator.IsCorrect(word, answer);
        var logged = answer.Length > AnswerValidator.MaxAnswerLength ? answer[..AnswerValidator.MaxAnswerLength] : answer;
        Emit((seq, at) => new AnswerSubmitted(seq, at, RoundId, playerId, logged, correct), now);
        if (!correct)
        {
            return AnswerOutcome.Wrong;
        }

        _solved.Add(playerId);
        var points = Scoring.RoundPoints(now - RoundStartedAt, CurrentRoundTime, _solved.Count, word.IsHard);
        player.Score += points;
        Emit((seq, at) => new PlayerSolved(seq, at, RoundId, playerId, _solved.Count, points), now);
        EndRoundIfEveryoneSolved(now);
        return AnswerOutcome.Correct;
    }

    public RoomError Disconnect(Guid playerId)
    {
        Tick();
        if (Find(playerId) is not { IsBot: false, IsActive: true } player)
        {
            return RoomError.UnknownPlayer;
        }

        player.DisconnectedAt = Now;
        EndRoundIfEveryoneSolved(Now);
        return RoomError.None;
    }

    public RoomError Reconnect(Guid playerId)
    {
        Tick();
        if (Find(playerId) is not { HasForfeited: false } player)
        {
            return RoomError.UnknownPlayer;
        }

        player.DisconnectedAt = null;
        return Touch();
    }

    /// <summary>Vuelve a la espera con los mismos jugadores y el marcador a cero.</summary>
    public RoomError Rematch(Guid requesterId)
    {
        var error = CheckHostAction(requesterId, RoomState.Finished);
        if (error != RoomError.None)
        {
            return error;
        }

        foreach (var player in _players)
        {
            player.Score = 0;
            player.Lives = null;
            player.EliminatedInRound = null;
            player.IsReady = player.IsBot;
        }

        State = RoomState.Waiting;
        return Touch();
    }

    /// <summary>
    /// Aplica todo lo que haya vencido, en orden y con la hora a la que debía ocurrir, aunque se llame tarde.
    /// </summary>
    public void Tick()
    {
        while (NextDeadline is { } due && due <= Now)
        {
            if (_players.Find(p => SeatExpiry(p) == due) is { } expired)
            {
                ExpireSeat(expired);
                continue;
            }

            switch (State)
            {
                case RoomState.Countdown:
                    StartRound(due);
                    break;
                case RoomState.Round:
                    EndRound(due);
                    break;
                case RoomState.RoundEnd when HasNextRound:
                    StartRound(due);
                    break;
                case RoomState.RoundEnd:
                    Finish(due);
                    break;
                default:
                    State = RoomState.Closed;
                    break;
            }
        }
    }

    public IReadOnlyList<Standing> GetStandings() =>
        [.. _players
            .OrderByDescending(Merit)
            .Select(p => new Standing(p.Id, p.DisplayName, p.Score, 1 + _players.Count(o => Merit(o).CompareTo(Merit(p)) > 0)))];

    /// <summary>Lo que ordena la clasificación: la ronda en que cayó (si cayó) y, a igualdad, los puntos.</summary>
    private static (int Survived, int Score) Merit(Player player) => (player.EliminatedInRound ?? int.MaxValue, player.Score);

    private bool HasNextRound => RoundNumber < Settings.MaxRounds
        && (Settings.Mode != GameMode.Survival
            || (_players.Count(p => p.IsAlive) > 1 && _players.Any(p => p.IsAlive && !p.IsBot)));

    private bool HasValidWords(IReadOnlyList<Word> words) =>
        words.Count == Settings.MaxRounds
        && words.All(w => w.Readings.Count > 0)
        && words.DistinctBy(w => w.Surface).Count() == words.Count;

    private void BeginMatch(IReadOnlyList<Word> words, TimeSpan countdown)
    {
        _words = [.. words];
        _events.Clear();
        RoundNumber = 0;
        foreach (var player in _players)
        {
            player.Lives = Settings.Mode == GameMode.Survival ? SurvivalRules.Lives : null;
        }

        MatchStartedAt = Now;
        State = RoomState.Countdown;
        PhaseEndsAt = MatchStartedAt + countdown;
        Emit((seq, at) => new CountdownStarted(seq, at, PhaseEndsAt), MatchStartedAt);
    }

    private void StartRound(DateTimeOffset at)
    {
        RoundNumber++;
        RoundId++;
        _solved.Clear();
        RoundStartedAt = at;
        PhaseEndsAt = at + CurrentRoundTime;
        State = RoomState.Round;
        var word = _words[RoundNumber - 1];
        Emit((seq, t) => new RoundStarted(seq, t, RoundId, RoundNumber, word.Id, word.Surface, word.Level, PhaseEndsAt), at);
    }

    private void EndRoundIfEveryoneSolved(DateTimeOffset at)
    {
        // Si no queda nadie conectado se espera al reloj, por si alguien vuelve.
        if (State == RoomState.Round
            && _players.Any(p => p.IsActive && p.IsAlive)
            && _players.All(p => !p.IsActive || !p.IsAlive || _solved.Contains(p.Id)))
        {
            EndRound(at);
        }
    }

    private void EndRound(DateTimeOffset at)
    {
        var word = _words[RoundNumber - 1];
        State = RoomState.RoundEnd;
        PhaseEndsAt = at + RoundEndTime;

        var missed = _players.Where(p => p.IsAlive && !_solved.Contains(p.Id)).ToList();
        foreach (var player in missed.Where(p => p.Lives is not null))
        {
            if (--player.Lives == 0)
            {
                player.EliminatedInRound = RoundNumber;
            }
        }

        Emit((seq, t) => new RoundEnded(
            seq, t, RoundId, word.Id, word.Surface, word.Readings, word.MeaningEn, [.. missed.Select(p => p.Id)], GetStandings()), at);
    }

    private void Finish(DateTimeOffset at)
    {
        State = RoomState.Finished;
        _lastActivityAt = at;
        Emit((seq, t) => new GameEnded(seq, t, GetStandings()), at);

        foreach (var player in _players.Where(p => p.HasForfeited).ToList())
        {
            Remove(player);
        }
    }

    private void ExpireSeat(Player player)
    {
        if (IsIdleState)
        {
            Remove(player);
            return;
        }

        player.HasForfeited = true;
        if (player.Lives is > 0)
        {
            player.Lives = 0;
            player.EliminatedInRound = RoundNumber;
        }

        if (player.Id == HostId)
        {
            TransferHost(player);
        }
    }

    private void Remove(Player player)
    {
        _players.Remove(player);
        if (player.Id == HostId)
        {
            TransferHost(player);
        }

        if (_players.TrueForAll(p => p.IsBot))
        {
            State = RoomState.Closed;
        }
    }

    private void TransferHost(Player leaving)
    {
        var candidates = _players.Where(p => p != leaving && !p.IsBot && !p.HasForfeited).ToList();
        if ((candidates.Find(p => p.IsActive) ?? candidates.FirstOrDefault()) is { } next)
        {
            HostId = next.Id;
        }
    }

    private RoomError AddPlayer(Guid id, string displayName, BotDifficulty? bot)
    {
        Tick();
        if (State != RoomState.Waiting)
        {
            return RoomError.WrongState;
        }

        if (Find(id) is not null)
        {
            return RoomError.AlreadyJoined;
        }

        if (_players.Count >= MaxPlayers)
        {
            return RoomError.RoomFull;
        }

        if (!TryCleanName(displayName, out var name))
        {
            return RoomError.InvalidName;
        }

        _players.Add(new Player(id, name, bot));
        return Touch();
    }

    private RoomError CheckHostAction(Guid requesterId, RoomState required)
    {
        Tick();
        if (State != required)
        {
            return RoomError.WrongState;
        }

        return requesterId == HostId ? RoomError.None : RoomError.NotHost;
    }

    private RoomError Touch()
    {
        _lastActivityAt = Now;
        return RoomError.None;
    }

    private void Emit(Func<int, TimeSpan, RoomEvent> create, DateTimeOffset at) =>
        _events.Add(create(_events.Count + 1, at - MatchStartedAt));

    private Player? Find(Guid id) => _players.Find(p => p.Id == id);

    private static DateTimeOffset? SeatExpiry(Player player) =>
        player.HasForfeited ? null : player.DisconnectedAt + ReconnectGrace;

    private static bool TryCleanName(string? raw, out string name)
    {
        name = raw?.Trim() ?? "";
        return name.Length is > 0 and <= MaxNameLength && !name.Any(char.IsControl);
    }
}
