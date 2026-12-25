// Prueba de carga: salas llenas de clientes SignalR reales que juegan una partida entera a la vez.
//   docker compose -f docker-compose.yml -f docker-compose.load.yml up --build -d
//   dotnet run -c Release --project tests/YomiGassen.LoadTests -- http://<IP del contenedor>:8080 100 400 1000
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using YomiGassen.LoadTests;

const int PlayersPerRoom = 5;
const int Rounds = 5;
var rampUp = TimeSpan.FromSeconds(10);

if (args.Length < 2 || !Uri.TryCreate(args[0], UriKind.Absolute, out var server))
{
    Console.Error.WriteLine("Uso: YomiGassen.LoadTests <url del servidor> <número de salas>…");
    return 1;
}

ThreadPool.SetMinThreads(200, 200);
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-ES");
var readings = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "words-sample.jsonl"))
    .Select(line => JsonDocument.Parse(line).RootElement)
    .Where(word => !word.TryGetProperty("Category", out _))
    .ToDictionary(w => w.GetProperty("Surface").GetString()!, w => w.GetProperty("Readings")[0].GetString()!);

Console.WriteLine("""
    | Conexiones | Salas | Partidas completas | Respuesta p50 / p95 / p99 | Difusión p50 / p95 / p99 | Inicio de ronda p95 | CPU media / máx. | Memoria máx. |
    | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
    """);
var failed = false;
foreach (var rooms in args.Skip(1).Select(a => int.Parse(a, CultureInfo.InvariantCulture)))
{
    var metrics = new Metrics();
    using var stop = new CancellationTokenSource();
    var usage = WatchServerAsync(stop.Token);
    await Task.WhenAll(Enumerable.Range(0, rooms).Select(async number =>
    {
        // Las salas se abren repartidas, y así sus rondas tampoco coinciden.
        await Task.Delay(rampUp * number / rooms);
        await new LoadRoom(server, number, PlayersPerRoom, Rounds, readings, metrics).PlayAsync();
    }));
    await stop.CancelAsync();
    var (cpu, memory) = await usage;

    Console.WriteLine(
        $"| {rooms * PlayersPerRoom:N0} | {rooms} | {metrics.Finished} | {Show(metrics.Answers)} | {Show(metrics.Broadcasts)} "
        + $"| {Metrics.Percentiles(metrics.RoundStarts).P95:N0} ms | {cpu.Average:N0} / {cpu.Max:N0} % | {memory} |");
    foreach (var error in metrics.Errors.CountBy(e => e).OrderByDescending(e => e.Value).Take(5))
    {
        failed = true;
        Console.Error.WriteLine($"  {error.Value} × {error.Key}");
    }
}

return failed ? 1 : 0;

static string Show(IEnumerable<double> values)
{
    var (p50, p95, p99, _) = Metrics.Percentiles(values);
    return $"{p50:N1} / {p95:N1} / {p99:N1} ms";
}

// Consumo del contenedor del servidor, según Docker; vacío si no se ejecuta en Docker Compose.
static async Task<((double Average, double Max) Cpu, string Memory)> WatchServerAsync(CancellationToken stop)
{
    var cpu = new List<double>();
    var (memory, bytes) = ("–", 0.0);
    while (!stop.IsCancellationRequested)
    {
        using var docker = Process.Start(new ProcessStartInfo("docker",
            ["stats", "--no-stream", "--format", "{{.CPUPerc}} {{.MemUsage}}", "yomi-gassen-server-1"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var parts = (await docker.StandardOutput.ReadToEndAsync(CancellationToken.None)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            break;
        }

        cpu.Add(double.Parse(parts[0].TrimEnd('%'), CultureInfo.InvariantCulture));
        if (parts[1].EndsWith("MiB", StringComparison.Ordinal)
            && double.Parse(parts[1][..^3], CultureInfo.InvariantCulture) is var used && used > bytes)
        {
            (bytes, memory) = (used, $"{used:N0} MiB");
        }
    }

    return (cpu.Count == 0 ? default : (cpu.Average(), cpu.Max()), memory);
}
