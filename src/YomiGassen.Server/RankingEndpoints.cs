using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;
using YomiGassen.Core.Ranking;
using YomiGassen.Infrastructure;
using YomiGassen.Server.Identity;

namespace YomiGassen.Server;

/// <summary>API REST de clasificaciones, perfil, historial y repeticiones.</summary>
public static class RankingEndpoints
{
    private const int PageSize = 50;
    private const int MatchesPageSize = 20;
    private const int MissedWords = 20;
    private const int HistoryPoints = 200;

    public static void MapRanking(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.Seasons, SeasonsAsync);
        app.MapGet(ApiRoutes.SeasonLeaderboard, (YomiDbContext db, TimeProvider time, CancellationToken ct, int? season, int after = 0) =>
            RankingQueries.SeasonAsync(db, season ?? Current(time).Id, after, PageSize, ct));
        app.MapGet(ApiRoutes.WeekLeaderboard, (YomiDbContext db, TimeProvider time, CancellationToken ct) =>
            RankingQueries.SinceAsync(db, WeekStart(time.GetUtcNow()), PageSize, ct));
        app.MapGet(ApiRoutes.FriendsLeaderboard, (ClaimsPrincipal user, YomiDbContext db, TimeProvider time, CancellationToken ct) =>
            RankingQueries.FriendsAsync(db, GuestTokens.PlayerIdOf(user), Current(time).Id, PageSize, ct)).RequireAuthorization();

        app.MapGet(ApiRoutes.Matches + "/{id:guid}/replay", async Task<Results<Ok<ReplayView>, NotFound>> (
            Guid id, YomiDbContext db, CancellationToken ct) =>
            await ReplayStore.LoadAsync(db, id, ct) is { } replay ? TypedResults.Ok(replay) : TypedResults.NotFound());

        var player = app.MapGroup(ApiRoutes.Players + "/{id:guid}");
        player.MapGet("", async Task<Results<Ok<PlayerProfile>, NotFound>> (
            Guid id, YomiDbContext db, TimeProvider time, CancellationToken ct) =>
            await RankingQueries.ProfileAsync(db, id, Current(time).Id, ct) is { } profile
                ? TypedResults.Ok(profile)
                : TypedResults.NotFound());
        player.MapGet("/rating", (Guid id, YomiDbContext db, CancellationToken ct) =>
            RankingQueries.RatingHistoryAsync(db, id, HistoryPoints, ct));
        player.MapGet("/matches", (Guid id, Guid? before, YomiDbContext db, CancellationToken ct) =>
            RankingQueries.MatchesAsync(db, id, before, MatchesPageSize, ct));
        player.MapGet("/missed", (Guid id, YomiDbContext db, CancellationToken ct) =>
            RankingQueries.MissedWordsAsync(db, id, MissedWords, ct));
    }

    /// <summary>Lunes a las 00:00 UTC.</summary>
    public static DateTimeOffset WeekStart(DateTimeOffset now)
    {
        var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        return today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
    }

    private static Season Current(TimeProvider time) => Season.At(time.GetUtcNow());

    /// <summary>De la más reciente a la más antigua. La actual figura siempre, aunque nadie haya jugado.</summary>
    private static async Task<IReadOnlyList<SeasonView>> SeasonsAsync(YomiDbContext db, TimeProvider time, CancellationToken ct)
    {
        var ids = await db.Seasons.Select(s => s.Id).ToListAsync(ct);
        return [.. ids.Append(Current(time).Id).Distinct().OrderDescending().Select(id => new Season(id)).Select(s =>
            new SeasonView(s.Id, s.Name, s.StartsAt.ToUnixTimeMilliseconds(), s.EndsAt.ToUnixTimeMilliseconds()))];
    }
}
