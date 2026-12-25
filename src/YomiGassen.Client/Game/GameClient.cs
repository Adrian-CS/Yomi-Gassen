using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using YomiGassen.Contracts;
using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Game;

public enum ConnectionStatus
{
    Disconnected,
    Connecting,
    Connected,
    Reconnecting,
}

public enum RoomExit
{
    None,
    Closed,
    Replaced,
}

/// <summary>Conexión con el servidor: identidad de invitado, reconexión y estado de la sala.</summary>
public sealed class GameClient(HttpClient http, IBrowser browser) : IAsyncDisposable
{
    private const string GuestKey = "yomi.guest";
    private const string NameKey = "yomi.name";

    /// <summary>El sitio se conserva 30 segundos, así que se insiste sobre todo al principio.</summary>
    private static readonly TimeSpan[] ReconnectDelays =
        [.. new[] { 0, 1, 2, 3, 5, 5, 5, 8, 15, 30 }.Select(s => TimeSpan.FromSeconds(s))];

    private readonly TimeProvider _time = TimeProvider.System;
    private HubConnection? _connection;
    private GuestSession? _guest;
    private string? _roomCode;
    private long _clockOffsetMs;

    public event Action? Changed;

    public GameState State { get; } = new();
    public ConnectionStatus Status { get; private set; }

    /// <summary>Por qué ha dejado de estar en la última sala, si no fue por decisión propia.</summary>
    public RoomExit Exit { get; private set; }
    /// <summary>En la cola de la partida rápida.</summary>
    public bool IsSearching { get; private set; }

    /// <summary>Sala que ha encontrado la partida rápida, hasta que se entra en alguna.</summary>
    public string? FoundRoom { get; private set; }
    public string? Token => _guest?.Token;
    public Guid PlayerId => _guest?.PlayerId ?? Guid.Empty;
    public string Name { get; private set; } = "";

    public long ServerNowMs => _time.GetUtcNow().ToUnixTimeMilliseconds() + _clockOffsetMs;

    /// <summary>Recupera la identidad guardada, si la hay, sin conectarse ni crear una nueva.</summary>
    public async Task LoadIdentityAsync() => _guest ??= await LoadGuestAsync();

    public async Task LoadNameAsync() => Name = await browser.LoadAsync(NameKey) ?? "";

    public async Task<CreateRoomResult> CreateRoomAsync(string name)
    {
        await PrepareAsync(name);
        var result = await Hub.InvokeAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), Name, new RoomSettings());
        _roomCode = result.Code;
        return result;
    }

    public async Task<RoomError> JoinRoomAsync(string code, string name)
    {
        await PrepareAsync(name);
        var error = await Hub.InvokeAsync<RoomError>(nameof(IGameHub.JoinRoom), code, Name);
        _roomCode = error == RoomError.None ? code : null;
        return error;
    }

    public async Task<RoomError> QuickMatchAsync(string name)
    {
        await PrepareAsync(name);
        var error = await Hub.InvokeAsync<RoomError>(nameof(IGameHub.QuickMatch), Name);

        // El aviso puede llegar antes que esta respuesta.
        Update(() => IsSearching = error == RoomError.None && FoundRoom is null);
        return error;
    }

    public async Task CancelQuickMatchAsync()
    {
        Update(() => IsSearching = false);
        if (Status == ConnectionStatus.Connected)
        {
            await Hub.InvokeAsync(nameof(IGameHub.CancelQuickMatch));
        }
    }

    public async Task LeaveRoomAsync()
    {
        _roomCode = null;
        Exit = RoomExit.None;
        State.Clear();
        if (Status == ConnectionStatus.Connected)
        {
            await Hub.InvokeAsync(nameof(IGameHub.LeaveRoom));
        }
    }

    public Task<RoomError> SetReadyAsync(bool ready) => CommandAsync(nameof(IGameHub.SetReady), ready);
    public Task<RoomError> UpdateSettingsAsync(RoomSettings settings) => CommandAsync(nameof(IGameHub.UpdateSettings), settings);
    public Task<RoomError> AddBotAsync(BotDifficulty difficulty) => CommandAsync(nameof(IGameHub.AddBot), difficulty);
    public Task<RoomError> RemoveBotAsync(Guid botId) => CommandAsync(nameof(IGameHub.RemoveBot), botId);
    public Task<RoomError> StartGameAsync() => CommandAsync(nameof(IGameHub.StartGame));
    public Task<RoomError> RematchAsync() => CommandAsync(nameof(IGameHub.Rematch));

    public Task<AnswerOutcome> SubmitAnswerAsync(int roundId, string answer) =>
        Hub.InvokeAsync<AnswerOutcome>(nameof(IGameHub.SubmitAnswer), roundId, answer);

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
    }

    private HubConnection Hub => _connection ?? throw new InvalidOperationException("Sin conexión.");

    private Task<RoomError> CommandAsync(string method, params object?[] args) => Hub.InvokeCoreAsync<RoomError>(method, args);

    private async Task PrepareAsync(string name)
    {
        Name = name.Trim();
        await browser.SaveAsync(NameKey, Name);
        Exit = RoomExit.None;
        IsSearching = false;
        FoundRoom = null;
        if (_connection?.State != HubConnectionState.Connected)
        {
            await ConnectAsync();
        }
    }

    private async Task ConnectAsync()
    {
        SetStatus(ConnectionStatus.Connecting);
        try
        {
            _guest = await LoadGuestAsync() ?? await NewGuestAsync();
            try
            {
                await StartConnectionAsync();
            }
            catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Token caducado o firmado con una clave anterior del servidor.
                _guest = await NewGuestAsync();
                await StartConnectionAsync();
            }

            await SyncClockAsync();
            SetStatus(ConnectionStatus.Connected);
        }
        catch
        {
            SetStatus(ConnectionStatus.Disconnected);
            throw;
        }
    }

    private async Task StartConnectionAsync()
    {
        if (_connection is { } previous)
        {
            _connection = null;
            await previous.DisposeAsync();
        }

        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(http.BaseAddress!, HubRoutes.Game), options =>
                options.AccessTokenProvider = () => Task.FromResult(_guest?.Token))
            .WithAutomaticReconnect(ReconnectDelays)
            .Build();

        connection.On<RoomSnapshot>(nameof(IGameClient.Snapshot), m => Update(() => State.Apply(m)));
        connection.On<RoomView>(nameof(IGameClient.RoomUpdated), m => Update(() => State.Apply(m)));
        connection.On<long>(nameof(IGameClient.CountdownStarted), m => Update(() => State.CountdownStarted(m)));
        connection.On<RoundView>(nameof(IGameClient.RoundStarted), m => Update(() => State.Apply(m)));
        connection.On<SolveView>(nameof(IGameClient.PlayerSolved), m => Update(() => State.Apply(m)));
        connection.On<RoundResult>(nameof(IGameClient.RoundEnded), m => Update(() => State.Apply(m)));
        connection.On<GameResult>(nameof(IGameClient.GameEnded), m => Update(() => State.Apply(m)));
        connection.On<string>(nameof(IGameClient.MatchFound), code => Update(() =>
        {
            IsSearching = false;
            FoundRoom = code;
        }));
        connection.On(nameof(IGameClient.RoomClosed), () => LoseRoom(RoomExit.Closed));
        connection.On(nameof(IGameClient.Replaced), () => LoseRoom(RoomExit.Replaced));

        connection.Reconnecting += _ => OnStatus(connection, ConnectionStatus.Reconnecting);
        connection.Closed += _ => OnStatus(connection, ConnectionStatus.Disconnected);
        connection.Reconnected += _ => RejoinAsync();

        _connection = connection;
        await connection.StartAsync();
    }

    /// <summary>La conexión nueva no está en ninguna sala: hay que volver a entrar para recuperar el sitio.</summary>
    private async Task RejoinAsync()
    {
        await SyncClockAsync();
        if (_roomCode is { } code
            && await Hub.InvokeAsync<RoomError>(nameof(IGameHub.JoinRoom), code, Name) != RoomError.None)
        {
            LoseRoom(RoomExit.Closed);
        }

        if (IsSearching)
        {
            await Hub.InvokeAsync<RoomError>(nameof(IGameHub.QuickMatch), Name);
        }

        SetStatus(ConnectionStatus.Connected);
    }

    private async Task SyncClockAsync() => _clockOffsetMs = await ClockSync.MeasureAsync(
        () => Hub.InvokeAsync<long>(nameof(IGameHub.GetServerTime)), _time);

    private async Task<GuestSession?> LoadGuestAsync()
    {
        try
        {
            return await browser.LoadAsync(GuestKey) is { } json ? JsonSerializer.Deserialize<GuestSession>(json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<GuestSession> NewGuestAsync()
    {
        using var response = await http.PostAsync(HubRoutes.Guests, null);
        response.EnsureSuccessStatusCode();
        var guest = (await response.Content.ReadFromJsonAsync<GuestSession>())!;
        await browser.SaveAsync(GuestKey, JsonSerializer.Serialize(guest));
        return guest;
    }

    private void LoseRoom(RoomExit reason) => Update(() =>
    {
        _roomCode = null;
        IsSearching = false;
        Exit = reason;
        State.Clear();
    });

    private Task OnStatus(HubConnection source, ConnectionStatus status)
    {
        if (source == _connection)
        {
            if (status == ConnectionStatus.Disconnected)
            {
                IsSearching = false;
            }

            SetStatus(status);
        }

        return Task.CompletedTask;
    }

    private void SetStatus(ConnectionStatus status) => Update(() => Status = status);

    private void Update(Action change)
    {
        change();
        Changed?.Invoke();
    }
}
