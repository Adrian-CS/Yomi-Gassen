namespace YomiGassen.Contracts;

// Los puntos de clasificación son la puntuación visible: habilidad menos dos desviaciones, redondeada.

public static class ApiRoutes
{
    public const string Seasons = "/api/seasons";
    public const string SeasonLeaderboard = "/api/leaderboards/season";
    public const string WeekLeaderboard = "/api/leaderboards/week";

    /// <summary>Necesita identificarse: los amigos son aquellos con quienes se ha compartido partida.</summary>
    public const string FriendsLeaderboard = "/api/leaderboards/friends";
    public const string Players = "/api/players";

    /// <summary>Con «/{id}/replay».</summary>
    public const string Matches = "/api/matches";
}

public sealed record RatingChange(Guid PlayerId, int Before, int After);

public sealed record SeasonView(int Id, string Name, long StartsAtMs, long EndsAtMs);

/// <param name="Points">Puntos de clasificación; en la tabla semanal, los ganados desde el lunes.</param>
public sealed record LeaderboardRow(int Position, Guid PlayerId, string Name, int Points, int Games);

/// <param name="Next">Valor de <c>after</c> para pedir la página siguiente, o <c>null</c> si es la última.</param>
public sealed record LeaderboardPage(IReadOnlyList<LeaderboardRow> Rows, int? Next);

/// <param name="Points"><c>null</c> si no ha jugado partidas clasificatorias esta temporada.</param>
public sealed record PlayerProfile(
    Guid Id, string Name, bool IsBot, int? Points, int? Position, int Matches, int Wins, int BestStreak, int CurrentStreak);

/// <param name="Change">Diferencia con la partida clasificatoria anterior.</param>
public sealed record RatingPoint(long AtMs, int Points, int Change);

/// <param name="Mode">race, survival o ranked.</param>
/// <param name="Players">Nombres en el orden final.</param>
/// <param name="Change">Puntos de clasificación ganados o perdidos, si contaba.</param>
public sealed record MatchSummary(
    Guid Id, string Mode, long EndedAtMs, int Rank, int Score, int? Change, string[] Players);

public sealed record MissedWord(string Surface, string[] Readings, string? MeaningEn, int Missed, int Seen);
