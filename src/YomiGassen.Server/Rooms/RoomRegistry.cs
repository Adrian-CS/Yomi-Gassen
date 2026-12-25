using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using YomiGassen.Contracts;
using YomiGassen.Core.Game;
using YomiGassen.Core.Words;
using YomiGassen.Server.Persistence;

namespace YomiGassen.Server.Rooms;

/// <summary>Salas abiertas en este servidor, por código.</summary>
public sealed class RoomRegistry(
    IHubContext<GameHub, IGameClient> hub, MatchSaver saver, TimeProvider time,
    IOptions<GameOptions> options, ILogger<RoomActor> logger)
{
    /// <summary>Sin 0/O, 1/I/L, para que el código se pueda dictar.</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int CodeLength = 6;

    private readonly ConcurrentDictionary<string, RoomActor> _rooms = new();

    public int Count => _rooms.Count;

    public RoomActor? Find(string? code) =>
        code is not null && _rooms.TryGetValue(code.Trim().ToUpperInvariant(), out var room) ? room : null;

    /// <returns><c>null</c> si se ha alcanzado el máximo de salas.</returns>
    public RoomActor? Create(Guid hostId, string hostName, RoomSettings settings) =>
        Open(() => new Room(time, hostId, hostName, settings));

    /// <returns><c>null</c> si se ha alcanzado el máximo de salas.</returns>
    public RoomActor? CreateRanked(
        IReadOnlyList<(Guid Id, string Name)> players, RoomSettings settings, IReadOnlyList<Word> words) =>
        Open(() => Room.CreateRanked(time, players, settings, words));

    private RoomActor? Open(Func<Room> create)
    {
        // El límite es orientativo: varias creaciones simultáneas pueden pasarlo por unas pocas.
        while (_rooms.Count < options.Value.MaxRooms)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
            var seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
            var actor = new RoomActor(code, create(), seed, hub, saver, time, logger);
            if (_rooms.TryAdd(code, actor))
            {
                _ = RunAsync(actor);
                return actor;
            }
        }

        return null;
    }

    private async Task RunAsync(RoomActor actor)
    {
        await Task.Yield();
        await actor.RunAsync();
        _rooms.TryRemove(actor.Code, out _);
    }
}
