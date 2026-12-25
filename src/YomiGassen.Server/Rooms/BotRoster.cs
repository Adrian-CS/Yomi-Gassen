using YomiGassen.Core.Bots;
using YomiGassen.Core.Game;

namespace YomiGassen.Server.Rooms;

/// <summary>
/// Identidades fijas de los bots. Así la tabla players no crece con cada partida y las estadísticas de
/// un mismo bot se acumulan.
/// </summary>
public static class BotRoster
{
    private static readonly string[] Names = ["Hana", "Ren", "Yuki", "Sora", "Mei", "Taro", "Koto"];

    /// <summary>Primer bot libre de esa dificultad; dos bots de una sala nunca comparten nombre.</summary>
    public static (Guid Id, string Name)? Next(Room room, BotDifficulty difficulty)
    {
        for (var slot = 0; slot < Names.Length; slot++)
        {
            if (!room.Players.Any(p => p.IsBot && p.DisplayName == Names[slot]))
            {
                return (new Guid(0x0B07, (short)difficulty, (short)slot, new byte[8]), Names[slot]);
            }
        }

        return null;
    }
}
