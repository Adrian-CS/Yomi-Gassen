using YomiGassen.Core.Bots;

namespace YomiGassen.Core.Game;

/// <summary>
/// Une una sala con sus bots. Los bots responden por <see cref="Room.SubmitAnswer"/>, igual que un humano.
/// Como <see cref="Room"/>, no es segura entre hilos y no arranca temporizadores.
/// </summary>
public sealed class GameSession(Room room, TimeProvider time, ulong seed)
{
    private readonly PriorityQueue<(Guid BotId, string Answer), (DateTimeOffset At, int Order)> _pending = new();
    private int _plannedRoundId;

    public Room Room { get; } = room;

    /// <summary>Próximo instante en el que hay que llamar a <see cref="Advance"/>.</summary>
    public DateTimeOffset? NextDue
    {
        get
        {
            PlanRound();
            var deadline = Room.NextDeadline;
            return _pending.TryPeek(out _, out var next) && next.At < deadline ? next.At : deadline;
        }
    }

    /// <summary>Procesa las respuestas de bots y los cambios de estado que ya toquen.</summary>
    public void Advance()
    {
        Room.Tick();
        PlanRound();
        while (_pending.TryPeek(out var item, out var next) && next.At <= time.GetUtcNow())
        {
            _pending.Dequeue();
            Room.SubmitAnswer(item.BotId, _plannedRoundId, item.Answer);
        }
    }

    private void PlanRound()
    {
        if (Room.CurrentWord is not { } word)
        {
            _pending.Clear();
            return;
        }

        if (_plannedRoundId == Room.RoundId)
        {
            return;
        }

        _plannedRoundId = Room.RoundId;
        _pending.Clear();
        var startedAt = Room.RoundStartedAt;
        var order = 0;
        for (var i = 0; i < Room.Players.Count; i++)
        {
            if (Room.Players[i] is not { Bot: { } difficulty, IsAlive: true } bot)
            {
                continue;
            }

            foreach (var planned in BotBrain.Plan(seed, i, Room.RoundId, difficulty, word, Room.CurrentRoundTime))
            {
                _pending.Enqueue((bot.Id, planned.Answer), (startedAt + planned.After, order++));
            }
        }
    }
}
