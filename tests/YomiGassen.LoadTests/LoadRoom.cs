using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;

namespace YomiGassen.LoadTests;

/// <summary>Una sala con sus jugadores, cada uno con su propia conexión, que juegan una partida entera.</summary>
internal sealed class LoadRoom(
    Uri server, int number, int size, int rounds, IReadOnlyDictionary<string, string> readings, Metrics metrics)
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMinutes(3);
    private static readonly HttpClient Http = new();

    /// <summary>Cuándo envió cada jugador su acierto de cada ronda.</summary>
    private readonly ConcurrentDictionary<(int RoundId, Guid Player), long> _sent = new();
    private readonly List<HubConnection> _connections = [];

    public async Task PlayAsync()
    {
        try
        {
            var settings = new RoomSettings { Rounds = rounds, SecondsPerRound = 5 };
            var players = await Task.WhenAll(Enumerable.Range(0, size).Select(seat => ConnectAsync(seat)));
            _connections.AddRange(players.Select(p => p.Hub));

            var host = players[0].Hub;
            var created = await host.InvokeAsync<CreateRoomResult>(nameof(IGameHub.CreateRoom), "Jugador 0", settings);
            Check(created.Error, "crear sala");
            for (var seat = 1; seat < size; seat++)
            {
                Check(await players[seat].Hub.InvokeAsync<RoomError>(nameof(IGameHub.JoinRoom), created.Code, $"Jugador {seat}"), "entrar");
                Check(await players[seat].Hub.InvokeAsync<RoomError>(nameof(IGameHub.SetReady), true), "listo");
            }

            Check(await host.InvokeAsync<RoomError>(nameof(IGameHub.StartGame)), "empezar");
            await Task.WhenAll(players.Select(p => p.Finished)).WaitAsync(MatchTimeout);
            metrics.CountFinished();
        }
        catch (Exception e)
        {
            metrics.Errors.Add(e.Message);
        }
        finally
        {
            await Task.WhenAll(_connections.Select(c => c.DisposeAsync().AsTask()));
        }
    }

    private async Task<(HubConnection Hub, Task Finished)> ConnectAsync(int seat)
    {
        // El servidor limita por IP; aquí hacemos de proxy y cada jugador llega con la suya.
        var id = (number * size) + seat;
        var ip = $"10.{id >> 16 & 255}.{id >> 8 & 255}.{id & 255}";
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, HubRoutes.Guests));
        request.Headers.Add("X-Forwarded-For", ip);
        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var guest = (await response.Content.ReadFromJsonAsync<GuestSession>())!;

        var hub = new HubConnectionBuilder().WithUrl(new Uri(server, HubRoutes.Game), options =>
        {
            options.AccessTokenProvider = () => Task.FromResult<string?>(guest.Token);
            options.Headers["X-Forwarded-For"] = ip;
        }).Build();

        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<RoomView>(nameof(IGameClient.RoomUpdated), _ => metrics.CountReceived());
        hub.On<RoundResult>(nameof(IGameClient.RoundEnded), _ => metrics.CountReceived());
        hub.On<GameResult>(nameof(IGameClient.GameEnded), _ =>
        {
            metrics.CountReceived();
            finished.TrySetResult();
        });
        hub.On<SolveView>(nameof(IGameClient.PlayerSolved), solve =>
        {
            metrics.CountReceived();
            if (solve.PlayerId != guest.PlayerId && _sent.TryGetValue((solve.RoundId, solve.PlayerId), out var at))
            {
                metrics.Broadcasts.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            }
        });
        hub.On<RoundView>(nameof(IGameClient.RoundStarted), round =>
        {
            metrics.CountReceived();

            // Cliente y servidor comparten máquina, y por tanto reloj.
            var startedAt = round.DeadlineMs - 5000;
            metrics.RoundStarts.Add(Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startedAt));
            _ = AnswerAsync(hub, guest.PlayerId, round);
        });
        hub.Closed += e =>
        {
            finished.TrySetException(e ?? new InvalidOperationException("Conexión cerrada."));
            return Task.CompletedTask;
        };
        await hub.StartAsync();
        return (hub, finished.Task);
    }

    /// <summary>Como una persona: piensa un rato, a veces se equivoca y vuelve a intentarlo.</summary>
    private async Task AnswerAsync(HubConnection hub, Guid player, RoundView round)
    {
        try
        {
            await Task.Delay(Random.Shared.Next(800, 3500));
            if (Random.Shared.Next(3) == 0)
            {
                await SubmitAsync("ちがう");
                await Task.Delay(Random.Shared.Next(300, 900));
            }

            _sent[(round.RoundId, player)] = Stopwatch.GetTimestamp();
            await SubmitAsync(readings[round.Surface]);
        }
        catch (Exception e)
        {
            metrics.Errors.Add(e.Message);
        }

        async Task SubmitAsync(string answer)
        {
            var started = Stopwatch.GetTimestamp();
            await hub.InvokeAsync<AnswerOutcome>(nameof(IGameHub.SubmitAnswer), round.RoundId, answer);
            metrics.Answers.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    private static void Check(RoomError error, string step)
    {
        if (error != RoomError.None)
        {
            throw new InvalidOperationException($"No se pudo {step}: {error}");
        }
    }
}
