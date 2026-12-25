using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using YomiGassen.Contracts;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;
using YomiGassen.Core.Ranking;
using YomiGassen.Infrastructure;
using YomiGassen.Server.Identity;
using YomiGassen.Server.Rooms;

namespace YomiGassen.Server;

/// <summary>Traduce las llamadas de los clientes a mensajes para el actor de su sala.</summary>
[Authorize]
public sealed class GameHub(
    RoomRegistry rooms, MatchQueue queue, ConnectionLimiter connections, YomiDbContext db, TimeProvider time, IOptions<GameOptions> options)
    : Hub<IGameClient>, IGameHub
{
    /// <summary>Datos que duran lo que la conexión. SignalR atiende sus llamadas de una en una.</summary>
    private sealed class ConnectionState(string ip)
    {
        public string Ip { get; } = ip;
        public RoomActor? Room { get; set; }
        public Queue<long> RecentAnswers { get; } = new();
    }

    private Guid PlayerId => GuestTokens.PlayerIdOf(Context.User!);

    /// <summary><c>null</c> si la conexión se rechazó al abrirse.</summary>
    private ConnectionState? State => Context.Items.TryGetValue(nameof(State), out var state) ? (ConnectionState?)state : null;

    public override Task OnConnectedAsync()
    {
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString() ?? "";
        if (connections.TryAcquire(ip))
        {
            Context.Items[nameof(State)] = new ConnectionState(ip);
        }
        else
        {
            Context.Abort();
        }

        return base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (State is { } state)
        {
            connections.Release(state.Ip);
            queue.Leave(PlayerId, Context.ConnectionId);
            if (state.Room is { } room)
            {
                await room.ConnectionLostAsync(PlayerId, Context.ConnectionId);
            }
        }
    }

    public long GetServerTime() => time.GetUtcNow().ToUnixTimeMilliseconds();

    public async Task<CreateRoomResult> CreateRoom(string displayName, RoomSettings settings)
    {
        if (settings is not { IsValid: true })
        {
            return new(RoomError.InvalidSettings, null);
        }

        if (!Room.IsValidName(displayName))
        {
            return new(RoomError.InvalidName, null);
        }

        if (rooms.Create(PlayerId, displayName, settings) is not { } room)
        {
            return new(RoomError.ServerFull, null);
        }

        var error = await EnterAsync(room, displayName);
        return new(error, error == RoomError.None ? room.Code : null);
    }

    public async Task<RoomError> JoinRoom(string code, string displayName) =>
        rooms.Find(code) is { } room ? await EnterAsync(room, displayName) : RoomError.RoomNotFound;

    public async Task<RoomError> QuickMatch(string displayName)
    {
        if (!Room.IsValidName(displayName))
        {
            return RoomError.InvalidName;
        }

        if (State is null)
        {
            return RoomError.ServerFull;
        }

        await LeaveRoom();
        var rating = await MatchStore.CurrentRatingAsync(db, PlayerId, Season.At(time.GetUtcNow()), Context.ConnectionAborted);
        queue.Enter(PlayerId, displayName, rating.Value, Context.ConnectionId);
        return RoomError.None;
    }

    public Task CancelQuickMatch()
    {
        queue.Leave(PlayerId, Context.ConnectionId);
        return Task.CompletedTask;
    }

    public async Task LeaveRoom()
    {
        if (State is { Room: { } room } state)
        {
            state.Room = null;
            await room.LeaveAsync(PlayerId, Context.ConnectionId);
        }
    }

    public Task<RoomError> SetReady(bool ready) => CommandAsync(room => room.SetReady(PlayerId, ready));

    public Task<RoomError> UpdateSettings(RoomSettings settings) => settings is null
        ? Task.FromResult(RoomError.InvalidSettings)
        : CommandAsync(room => room.UpdateSettings(PlayerId, settings));

    public Task<RoomError> AddBot(BotDifficulty difficulty) => !Enum.IsDefined(difficulty)
        ? Task.FromResult(RoomError.InvalidSettings)
        : CommandAsync(room => BotRoster.Next(room, difficulty) is { } bot
            ? room.AddBot(PlayerId, bot.Id, bot.Name, difficulty)
            : RoomError.RoomFull);

    public Task<RoomError> RemoveBot(Guid botId) => CommandAsync(room => room.RemoveBot(PlayerId, botId));

    public async Task<RoomError> StartGame()
    {
        if (State?.Room is not { } room)
        {
            return RoomError.RoomNotFound;
        }

        var (error, settings) = await room.PrepareStartAsync(PlayerId);
        if (error != RoomError.None)
        {
            return error;
        }

        var words = await WordPicker.PickAsync(db, settings!, Context.ConnectionAborted);
        return await room.StartAsync(PlayerId, settings!, words);
    }

    public Task<RoomError> Rematch() => CommandAsync(room => room.Rematch(PlayerId));

    public Task<AnswerOutcome> SubmitAnswer(int roundId, string answer) =>
        State is { Room: { } room } state && AllowAnswer(state)
            ? room.AnswerAsync(PlayerId, Context.ConnectionId, roundId, answer ?? "")
            : Task.FromResult(AnswerOutcome.Rejected);

    private async Task<RoomError> EnterAsync(RoomActor room, string displayName)
    {
        if (State is not { } state)
        {
            return RoomError.ServerFull;
        }

        queue.Leave(PlayerId, Context.ConnectionId);
        if (state.Room is not null && state.Room != room)
        {
            await LeaveRoom();
        }

        var error = await room.JoinAsync(PlayerId, displayName, Context.ConnectionId);
        state.Room = error == RoomError.None ? room : null;
        return error;
    }

    private Task<RoomError> CommandAsync(Func<Room, RoomError> command) =>
        State?.Room is { } room ? room.CommandAsync(command) : Task.FromResult(RoomError.RoomNotFound);

    private bool AllowAnswer(ConnectionState state)
    {
        var now = time.GetTimestamp();
        var recent = state.RecentAnswers;
        while (recent.TryPeek(out var oldest) && time.GetElapsedTime(oldest, now) >= TimeSpan.FromSeconds(1))
        {
            recent.Dequeue();
        }

        if (recent.Count >= options.Value.MaxAnswersPerSecond)
        {
            return false;
        }

        recent.Enqueue(now);
        return true;
    }
}
