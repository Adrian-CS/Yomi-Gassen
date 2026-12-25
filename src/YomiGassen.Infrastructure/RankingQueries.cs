using System.Data.Common;
using Dapper;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;

namespace YomiGassen.Infrastructure;

/// <summary>
/// Clasificaciones, perfil e historial. El SQL es público para que la medición de rendimiento use el mismo.
/// </summary>
public static class RankingQueries
{
    public const string RefreshSql = "refresh materialized view concurrently leaderboard";

    /// <summary>Paginada por clave: «row» es única dentro de la temporada, aunque haya empates de posición.</summary>
    public const string SeasonSql = """
        select position, player_id as playerid, name, points, games
        from leaderboard
        where season_id = @season and row > @after
        order by row
        limit @limit
        """;

    /// <summary>Puntos ganados en partidas clasificatorias desde un instante.</summary>
    public const string SinceSql = """
        with gains as (
          select mp.player_id, sum(mp.rating_after - mp.rating_before) as gained, count(*) as games
          from matches m
          join match_players mp on mp.match_id = m.id
          where m.season_id is not null and m.ended_at >= @since
          group by mp.player_id
        )
        select rank() over (order by round(g.gained) desc)::int as position,
               g.player_id as playerid, p.display_name as name, round(g.gained)::int as points, g.games::int as games
        from gains g
        join players p on p.id = g.player_id
        order by position, g.player_id
        limit @limit
        """;

    /// <summary>El jugador y las personas con las que ha compartido alguna partida.</summary>
    public const string FriendsSql = """
        with friends as (
          select distinct other.player_id
          from match_players mine
          join match_players other on other.match_id = mine.match_id
          where mine.player_id = @player
        )
        select rank() over (order by round(r.visible) desc)::int as position,
               r.player_id as playerid, p.display_name as name, round(r.visible)::int as points, r.games
        from friends f
        join ratings r on r.season_id = @season and r.player_id = f.player_id
        join players p on p.id = r.player_id
        order by position, r.player_id
        limit @limit
        """;

    /// <summary>
    /// Las rachas son «islas»: dentro de una serie de victorias, la diferencia entre el número de partida y
    /// el número de victoria no cambia.
    /// </summary>
    public const string ProfileSql = """
        with games as (
          select m.ended_at, mp.final_rank = 1 as won,
                 row_number() over (order by m.ended_at, m.id)
                   - row_number() over (partition by mp.final_rank = 1 order by m.ended_at, m.id) as island
          from match_players mp
          join matches m on m.id = mp.match_id
          where mp.player_id = @player
        ), streaks as (
          select won, count(*) as length, max(ended_at) as last_at
          from games
          group by won, island
        ), totals as (
          select coalesce(sum(length), 0)::int as matches,
                 coalesce(sum(length) filter (where won), 0)::int as wins,
                 coalesce(max(length) filter (where won), 0)::int as best,
                 coalesce((select case when won then length else 0 end from streaks order by last_at desc limit 1), 0)::int as current
          from streaks
        )
        select p.id, p.display_name as name, p.is_bot as isbot, round(r.visible)::int as points, l.position,
               t.matches, t.wins, t.best as beststreak, t.current as currentstreak
        from players p
        cross join totals t
        left join ratings r on r.season_id = @season and r.player_id = p.id
        left join leaderboard l on l.season_id = @season and l.player_id = p.id
        where p.id = @player
        """;

    /// <summary>Evolución: cada partida clasificatoria y su diferencia con la anterior.</summary>
    public const string RatingHistorySql = """
        with ranked as (
          select m.ended_at, m.id, mp.rating_after,
                 lag(mp.rating_after, 1, mp.rating_before) over (order by m.ended_at, m.id) as previous
          from match_players mp
          join matches m on m.id = mp.match_id
          where mp.player_id = @player and mp.rating_after is not null
        ), latest as (
          select * from ranked order by ended_at desc, id desc limit @limit
        )
        select (extract(epoch from ended_at) * 1000)::bigint as atms, round(rating_after)::int as points,
               (round(rating_after) - round(previous))::int as change
        from latest
        order by ended_at, id
        """;

    public const string MatchesSql = """
        with page as (
          select m.id, m.mode, m.ended_at, mp.final_rank, mp.score, mp.rating_before, mp.rating_after
          from match_players mp
          join matches m on m.id = mp.match_id
          where mp.player_id = @player
            and (@before::uuid is null or (m.ended_at, m.id) < (select ended_at, id from matches where id = @before))
          order by m.ended_at desc, m.id desc
          limit @limit
        )
        select page.id, page.mode, (extract(epoch from page.ended_at) * 1000)::bigint as endedatms,
               page.final_rank::int as rank, page.score,
               (round(page.rating_after) - round(page.rating_before))::int as change, others.names as players
        from page
        cross join lateral (
          select array_agg(p.display_name order by o.final_rank, p.id) as names
          from match_players o
          join players p on p.id = o.player_id
          where o.match_id = page.id
        ) others
        order by page.ended_at desc, page.id desc
        """;

    /// <summary>Cada final de ronda guarda quién no acertó; de ahí salen las palabras que más se resisten.</summary>
    public const string MissedWordsSql = """
        select max(e.payload ->> 'surface') as surface,
               array(select jsonb_array_elements_text((array_agg(e.payload -> 'readings' order by e.match_id desc))[1])) as readings,
               max(e.payload ->> 'meaningEn') as meaningen,
               count(*) filter (where jsonb_exists(e.payload -> 'missed', @player::text))::int as missed,
               count(*)::int as seen
        from match_players mp
        join match_events e on e.match_id = mp.match_id and e.type = 'round_ended'
        where mp.player_id = @player and e.payload ? 'missed'
        group by e.payload ->> 'wordId'
        having count(*) filter (where jsonb_exists(e.payload -> 'missed', @player::text)) > 0
        order by missed desc, seen, surface
        limit @limit
        """;

    private static readonly TimeSpan RefreshTimeout = TimeSpan.FromMinutes(1);

    static RankingQueries() => SqlMapper.AddTypeHandler(new TextArrayHandler());

    public static Task RefreshLeaderboardAsync(YomiDbContext db, CancellationToken ct = default) =>
        db.Database.GetDbConnection().ExecuteAsync(
            new CommandDefinition(RefreshSql, commandTimeout: (int)RefreshTimeout.TotalSeconds, cancellationToken: ct));

    public static async Task<LeaderboardPage> SeasonAsync(
        YomiDbContext db, int season, int after, int limit, CancellationToken ct = default)
    {
        var rows = await QueryAsync<LeaderboardRow>(db, SeasonSql, new { season, after, limit }, ct);
        return new(rows, rows.Count == limit ? after + limit : null);
    }

    public static async Task<LeaderboardPage> SinceAsync(
        YomiDbContext db, DateTimeOffset since, int limit, CancellationToken ct = default) =>
        new(await QueryAsync<LeaderboardRow>(db, SinceSql, new { since, limit }, ct), null);

    public static async Task<LeaderboardPage> FriendsAsync(
        YomiDbContext db, Guid player, int season, int limit, CancellationToken ct = default) =>
        new(await QueryAsync<LeaderboardRow>(db, FriendsSql, new { player, season, limit }, ct), null);

    public static async Task<PlayerProfile?> ProfileAsync(
        YomiDbContext db, Guid player, int season, CancellationToken ct = default) =>
        (await QueryAsync<PlayerProfile>(db, ProfileSql, new { player, season }, ct)).SingleOrDefault();

    public static Task<IReadOnlyList<RatingPoint>> RatingHistoryAsync(
        YomiDbContext db, Guid player, int limit, CancellationToken ct = default) =>
        QueryAsync<RatingPoint>(db, RatingHistorySql, new { player, limit }, ct);

    /// <param name="before">Última partida ya recibida, para pedir las anteriores.</param>
    public static Task<IReadOnlyList<MatchSummary>> MatchesAsync(
        YomiDbContext db, Guid player, Guid? before, int limit, CancellationToken ct = default) =>
        QueryAsync<MatchSummary>(db, MatchesSql, new { player, before, limit }, ct);

    public static Task<IReadOnlyList<MissedWord>> MissedWordsAsync(
        YomiDbContext db, Guid player, int limit, CancellationToken ct = default) =>
        QueryAsync<MissedWord>(db, MissedWordsSql, new { player, limit }, ct);

    private static async Task<IReadOnlyList<T>> QueryAsync<T>(
        YomiDbContext db, string sql, object parameters, CancellationToken ct)
    {
        DbConnection connection = db.Database.GetDbConnection();
        return (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: ct))).AsList();
    }

    /// <summary>Npgsql anuncia las columnas text[] como <see cref="Array"/>, y Dapper no sabe que son string[].</summary>
    private sealed class TextArrayHandler : SqlMapper.TypeHandler<string[]>
    {
        public override string[] Parse(object value) => (string[])value;

        public override void SetValue(System.Data.IDbDataParameter parameter, string[]? value) =>
            parameter.Value = (object?)value ?? DBNull.Value;
    }
}
