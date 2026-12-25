// Mide las consultas de clasificación e historial con un millón de eventos y escribe el informe en Markdown:
//   dotnet run -c Release --project tests/YomiGassen.Benchmarks docs/consultas.md
using System.Globalization;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using YomiGassen.Infrastructure;

if (args is not [var output])
{
    Console.Error.WriteLine("Falta la ruta del informe.");
    return 1;
}

const int Season = 1;
const int Runs = 11;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-ES");
await using var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
await container.StartAsync();
await using var db = YomiDbContext.Create(container.GetConnectionString());
await db.Database.MigrateAsync();
var connection = db.Database.GetDbConnection();
await connection.OpenAsync();

Console.WriteLine("Generando datos…");
using (var reader = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("seed.sql")!))
{
    await connection.ExecuteAsync(await reader.ReadToEndAsync(), new { season = Season }, commandTimeout: 600);
}

await connection.ExecuteAsync("vacuum analyze", commandTimeout: 600);

// El peor caso: quien más partidas ha jugado, y la última página de la tabla.
var player = await connection.QuerySingleAsync<Guid>(
    "select player_id from match_players group by player_id order by count(*) desc limit 1");
var played = await connection.QuerySingleAsync<int>("select count(*) from match_players where player_id = @player", new { player });
var middle = await connection.QuerySingleAsync<Guid>("""
    select m.id from matches m join match_players mp on mp.match_id = m.id
    where mp.player_id = @player order by m.ended_at offset @half limit 1
    """, new { player, half = played / 2 });

(string Name, string Sql, object Parameters)[] queries =
[
    ("Clasificación de temporada, primera página", RankingQueries.SeasonSql, new { season = Season, after = 0, limit = 50 }),
    ("Clasificación de temporada, última página", RankingQueries.SeasonSql, new { season = Season, after = 4950, limit = 50 }),
    ("Clasificación semanal", RankingQueries.SinceSql, new { since = DateTimeOffset.UtcNow.AddDays(-7), limit = 50 }),
    ("Clasificación entre amigos", RankingQueries.FriendsSql, new { player, season = Season, limit = 50 }),
    ("Perfil con rachas", RankingQueries.ProfileSql, new { player, season = Season }),
    ("Evolución de la puntuación", RankingQueries.RatingHistorySql, new { player, limit = 200 }),
    ("Historial, primera página", RankingQueries.MatchesSql, new { player, before = (Guid?)null, limit = 20 }),
    ("Historial, página central", RankingQueries.MatchesSql, new { player, before = (Guid?)middle, limit = 20 }),
    ("Palabras que más se fallan", RankingQueries.MissedWordsSql, new { player, limit = 20 }),
    ("Refrescar la clasificación (en segundo plano)", RankingQueries.RefreshSql, new { }),
];

var results = new List<(string Name, double Median, double Max, string? Plan)>();
foreach (var (name, sql, parameters) in queries)
{
    var explained = sql != RankingQueries.RefreshSql;
    var times = new List<double>();
    string? plan = null;
    for (var run = 0; run < Runs; run++)
    {
        if (explained)
        {
            plan = string.Join('\n', await connection.QueryAsync<string>("explain (analyze, buffers) " + sql, parameters));
            times.Add(Regex.Matches(plan, @"(?:Planning|Execution) Time: ([\d.]+)")
                .Sum(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
        }
        else
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            await connection.ExecuteAsync(sql);
            times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    results.Add((name, times.Order().ElementAt(Runs / 2), times.Max(), plan));
}

var events = await connection.QuerySingleAsync<int>("select count(*) from match_events");
var matches = await connection.QuerySingleAsync<int>("select count(*) from matches");
await using var report = new StreamWriter(output);
report.WriteLine($"""
    # Rendimiento de las consultas

    {events:N0} eventos, {matches:N0} partidas y 5.000 jugadores en {await connection.QuerySingleAsync<string>("select split_part(version(), ' on ', 1)")},
    en un contenedor con la configuración por defecto ({Environment.ProcessorCount} núcleos). Las consultas de un jugador usan
    el que más ha jugado: {played:N0} partidas. Los tiempos son planificación más ejecución según `EXPLAIN (ANALYZE, BUFFERS)`,
    con {Runs} repeticiones y los datos ya en memoria.

    Se genera con `dotnet run -c Release --project tests/YomiGassen.Benchmarks docs/consultas.md`.

    | Consulta | Mediana | Máximo |
    | --- | ---: | ---: |
    """);
foreach (var (name, median, max, _) in results)
{
    report.WriteLine($"| {name} | {median:N1} ms | {max:N1} ms |");
}

report.WriteLine("\n## Planes de ejecución");
foreach (var (name, _, _, plan) in results.Where(r => r.Plan is not null))
{
    report.WriteLine($"\n### {name}\n\n```\n{plan}\n```");
}

return 0;
