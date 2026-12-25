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
    Task GameEnded(GameResult result);
    Task RoomClosed();

    /// <summary>El mismo jugador ha entrado desde otra pestaña o dispositivo; esta conexión deja la sala.</summary>
    Task Replaced();
}

public static class HubRoutes
{
    public const string Game = "/hubs/game";
    public const string Guests = "/api/guests";
}
