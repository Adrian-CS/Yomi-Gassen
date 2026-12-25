namespace YomiGassen.Server;

public sealed class GameOptions
{
    public const string Section = "Game";

    public int MaxRooms { get; set; } = 200;
    public int MaxConnectionsPerIp { get; set; } = 20;
    public int MaxAnswersPerSecond { get; set; } = 5;
}
