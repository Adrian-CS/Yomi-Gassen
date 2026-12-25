using Testcontainers.PostgreSql;

namespace YomiGassen.Integration.Tests;

/// <summary>
/// Un único PostgreSQL para todos los tests; cada clase usa sus propias bases de datos, así que se ejecutan
/// en paralelo. Testcontainers borra el contenedor cuando acaba el proceso.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(async () =>
    {
        var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await container.StartAsync();
        return container;
    });

    private string _connectionString = "";

    public string ConnectionString(string database) =>
        new Npgsql.NpgsqlConnectionStringBuilder(_connectionString) { Database = database }.ConnectionString;

    public async Task InitializeAsync() => _connectionString = (await Container.Value).GetConnectionString();

    public Task DisposeAsync() => Task.CompletedTask;
}
