using YomiGassen.Core.Bots;

namespace YomiGassen.Core.Game;

public sealed class Player
{
    internal Player(Guid id, string displayName, BotDifficulty? bot)
    {
        Id = id;
        DisplayName = displayName;
        Bot = bot;
        IsReady = bot is not null;
    }

    public Guid Id { get; }
    public string DisplayName { get; }
    public BotDifficulty? Bot { get; }
    public bool IsBot => Bot is not null;
    public bool IsReady { get; internal set; }
    public int Score { get; internal set; }

    /// <summary>Momento en que perdió la conexión, o <c>null</c> si está conectado.</summary>
    public DateTimeOffset? DisconnectedAt { get; internal set; }

    /// <summary>Agotó el margen de reconexión en plena partida: conserva su puntuación, pero ya no juega.</summary>
    public bool HasForfeited { get; internal set; }

    public bool IsActive => DisconnectedAt is null && !HasForfeited;
}
