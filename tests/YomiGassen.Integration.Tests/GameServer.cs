using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;
using YomiGassen.Infrastructure;

namespace YomiGassen.Integration.Tests;

/// <summary>El servidor completo sobre Kestrel, con sockets de verdad y el reloj del juego acelerado.</summary>
public sealed class GameServer(PostgresFixture postgres, string database) : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const double Speed = 8;

    public string ConnectionString { get; } = postgres.ConnectionString(database);

    /// <summary>Lecturas de las palabras cargadas, para que los clientes de prueba puedan acertar.</summary>
    public IReadOnlyDictionary<string, string> Readings { get; private set; } = new Dictionary<string, string>();

    public Uri BaseAddress { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var kana = "かきくけこさしすせそ";
        WordRow[] words = [.. Enumerable.Range(0, 45).Select(i => new WordRow
        {
            Id = i + 1,
            Surface = $"語{i}",
            Readings = [$"こ{kana[i / 10]}{kana[i % 10]}"],
            MeaningEn = $"word {i}",
            // 5 por nivel y 15 más del último, que son las que pide una partida de supervivencia.
            Level = (short)(i < 30 ? i % Word.MaxLevel + 1 : Word.MaxLevel),
        })];
        await WordImportStore.SyncAsync(ConnectionString, "general", words);
        Readings = words.ToDictionary(w => w.Surface, w => w.Readings[0]);

        UseKestrel(0);
        StartServer();
        BaseAddress = ClientOptions.BaseAddress;
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Yomi", ConnectionString);
        builder.UseSetting("Game:MaxConnectionsPerIp", "1000");
        builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new ScaledTimeProvider(Speed)));
    }

    public HttpClient CreateApi(GuestSession? guest = null)
    {
        var http = new HttpClient { BaseAddress = BaseAddress };
        if (guest is not null)
        {
            http.DefaultRequestHeaders.Authorization = new("Bearer", guest.Token);
        }

        return http;
    }

    public async Task<GuestSession> NewGuestAsync()
    {
        using var http = new HttpClient { BaseAddress = BaseAddress };
        using var response = await http.PostAsync(HubRoutes.Guests, null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<GuestSession>())!;
    }

    /// <summary>Espera a que se guarde la partida, que ocurre en segundo plano.</summary>
    public async Task<MatchRow> WaitForMatchAsync(Guid id)
    {
        await using var db = YomiDbContext.Create(ConnectionString);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await db.Matches.AsNoTracking().Include(m => m.Players).Include(m => m.Events)
                .SingleOrDefaultAsync(m => m.Id == id) is { } match)
            {
                return match;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("La partida no se ha guardado.");
    }

    public async Task<TestPlayer> ConnectAsync(string name, GuestSession? guest = null)
    {
        guest ??= await NewGuestAsync();
        var player = new TestPlayer(name, guest, new Uri(BaseAddress, HubRoutes.Game));
        await player.StartAsync();
        return player;
    }
}

/// <summary>Cliente SignalR real que anota todo lo que recibe.</summary>
public sealed class TestPlayer : IAsyncDisposable
{
    private readonly HubConnection _connection;
    private readonly ConcurrentQueue<object> _received = new();
    private readonly SemaphoreSlim _arrived = new(0);

    public TestPlayer(string name, GuestSession guest, Uri hub)
    {
        Name = name;
        Guest = guest;
        _connection = new HubConnectionBuilder()
            .WithUrl(hub, options => options.AccessTokenProvider = () => Task.FromResult<string?>(guest.Token))
            .Build();

        On<RoomSnapshot>(nameof(IGameClient.Snapshot));
        On<RoomView>(nameof(IGameClient.RoomUpdated));
        On<long>(nameof(IGameClient.CountdownStarted));
        On<RoundView>(nameof(IGameClient.RoundStarted));
        On<SolveView>(nameof(IGameClient.PlayerSolved));
        On<RoundResult>(nameof(IGameClient.RoundEnded));
        On<GameResult>(nameof(IGameClient.GameEnded));
        On<string>(nameof(IGameClient.MatchFound));
        _connection.On(nameof(IGameClient.Replaced), () => Add(nameof(IGameClient.Replaced)));
        _connection.On(nameof(IGameClient.RoomClosed), () => Add(nameof(IGameClient.RoomClosed)));
    }

    public string Name { get; }
    public GuestSession Guest { get; }
    public Guid Id => Guest.PlayerId;

    /// <summary>Se ejecuta al empezar cada ronda.</summary>
    public Func<RoundView, Task>? OnRound { get; set; }

    public IEnumerable<T> Received<T>() => _received.OfType<T>();

    public Task StartAsync() => _connection.StartAsync();

    public Task<T> CallAsync<T>(string method, params object?[] args) => _connection.InvokeCoreAsync<T>(method, args);

    public Task<AnswerOutcome> AnswerAsync(RoundView round, string answer) =>
        CallAsync<AnswerOutcome>(nameof(IGameHub.SubmitAnswer), round.RoundId, answer);

    public Task<RoomError> JoinAsync(string code) => CallAsync<RoomError>(nameof(IGameHub.JoinRoom), code, Name);

    public async Task<string> CreateRoomAsync(RoomSettings settings)
    {
        var created = await CallAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), Name, settings);
        Assert.Equal(RoomError.None, created.Error);
        return created.Code!;
    }

    /// <summary>Primer mensaje de ese tipo que cumple la condición, haya llegado ya o no.</summary>
    public async Task<T> WaitForAsync<T>(Func<T, bool>? matches = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            foreach (var message in _received.OfType<T>())
            {
                if (matches is null || matches(message))
                {
                    return message;
                }
            }

            try
            {
                await _arrived.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"{Name} no ha recibido {typeof(T).Name}. Recibido: {string.Join(", ", _received)}");
            }
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private void On<T>(string method) where T : notnull => _connection.On<T>(method, message =>
    {
        Add(message);
        if (message is RoundView round && OnRound is { } play)
        {
            // Sin esperar: dentro del manejador, la llamada al hub bloquearía la recepción.
            _ = Task.Run(() => play(round));
        }
    });

    private void Add(object message)
    {
        _received.Enqueue(message);
        _arrived.Release();
    }
}
