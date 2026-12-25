using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Contracts;

/// <summary>Métodos que el cliente invoca en <see cref="HubRoutes.Game"/>.</summary>
public interface IGameHub
{
    /// <summary>Hora del servidor en milisegundos, para calcular el desfase del reloj del cliente.</summary>
    long GetServerTime();

    /// <summary>Crea la sala y entra en ella. Antes de responder llega <see cref="IGameClient.Snapshot"/>.</summary>
    Task<CreateRoomResult> CreateRoom(string displayName, RoomSettings settings);

    /// <summary>Entra, o vuelve a su sitio si ya estaba. Antes de responder llega <see cref="IGameClient.Snapshot"/>.</summary>
    Task<RoomError> JoinRoom(string code, string displayName);

    /// <summary>Entra en la cola de la partida clasificatoria; cuando hay rivales llega <see cref="IGameClient.MatchFound"/>.</summary>
    Task<RoomError> QuickMatch(string displayName);
    Task CancelQuickMatch();
    Task LeaveRoom();
    Task<RoomError> SetReady(bool ready);
    Task<RoomError> UpdateSettings(RoomSettings settings);
    Task<RoomError> AddBot(BotDifficulty difficulty);
    Task<RoomError> RemoveBot(Guid botId);
    Task<RoomError> StartGame();
    Task<RoomError> Rematch();
    Task<AnswerOutcome> SubmitAnswer(int roundId, string answer);
}

/// <summary>Mensajes que el servidor envía a los clientes de una sala.</summary>
public interface IGameClient
{
    Task Snapshot(RoomSnapshot snapshot);
    Task RoomUpdated(RoomView room);
    Task CountdownStarted(long roundStartsAtMs);
    Task RoundStarted(RoundView round);
    Task PlayerSolved(SolveView solve);
    Task RoundEnded(RoundResult result);
    /// <summary>En las clasificatorias se repite con los cambios de puntuación en cuanto se guardan.</summary>
    Task GameEnded(GameResult result);
    Task RoomClosed();

    /// <summary>Hay rivales: su sitio ya está reservado y se entra con <see cref="IGameHub.JoinRoom"/>.</summary>
    Task MatchFound(string code);

    /// <summary>El mismo jugador ha entrado desde otra pestaña o dispositivo; esta conexión deja la sala.</summary>
    Task Replaced();
}

public static class HubRoutes
{
    public const string Game = "/hubs/game";
    public const string Guests = "/api/guests";
}
