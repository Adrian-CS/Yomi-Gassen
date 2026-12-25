using YomiGassen.Contracts;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Game;

/// <summary>Lo que el cliente sabe de la sala, a partir de los mensajes del servidor.</summary>
public sealed class GameState
{
    private readonly List<SolveView> _solves = [];

    public RoomView? Room { get; private set; }

    /// <summary>Fin de la cuenta atrás o de la ronda, en hora del servidor.</summary>
    public long PhaseEndsAtMs { get; private set; }
    public RoundView? Round { get; private set; }

    /// <summary>Quién ha acertado en la ronda actual, por orden.</summary>
    public IReadOnlyList<SolveView> Solves => _solves;
    public RoundResult? Result { get; private set; }
    public GameResult? Game { get; private set; }

    public void Apply(RoomSnapshot snapshot)
    {
        Room = snapshot.Room;
        PhaseEndsAtMs = snapshot.PhaseEndsAtMs;
        Round = snapshot.Round;
        Result = snapshot.Result;
        Game = snapshot.Game;
        _solves.Clear();
        _solves.AddRange(snapshot.Solves);
    }

    public void Apply(RoomView room)
    {
        Room = room;
        if (room.State is RoomState.Waiting or RoomState.Countdown)
        {
            Round = null;
            Result = null;
            Game = null;
            _solves.Clear();
        }
    }

    public void CountdownStarted(long roundStartsAtMs) => PhaseEndsAtMs = roundStartsAtMs;

    public void Apply(RoundView round)
    {
        Round = round;
        PhaseEndsAtMs = round.DeadlineMs;
        Result = null;
        _solves.Clear();
    }

    public void Apply(SolveView solve)
    {
        if (solve.RoundId == Round?.RoundId)
        {
            _solves.Add(solve);
        }
    }

    public void Apply(RoundResult result) => Result = result;

    public void Apply(GameResult game) => Game = game;

    public void Clear()
    {
        Room = null;
        Round = null;
        Result = null;
        Game = null;
        _solves.Clear();
    }
}
