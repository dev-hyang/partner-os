using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Persistence;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PartnerOs.IntegrationTests.PostgresFixture))]

namespace PartnerOs.IntegrationTests;

/// <summary>
/// One empty Postgres database per test run. Default: Testcontainers (pgvector/pgvector:pg17), as in CI.
/// Fallback when Docker is not reachable from this machine (STATUS.md blocker): set PARTNEROS_TEST_DB to a
/// server connection string, and the run uses a throwaway database on that server, dropped afterwards.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string FallbackVariable = "PARTNEROS_TEST_DB";
    private const string ThrowawayPrefix = "partneros_test_";

    private PostgreSqlContainer? container;
    private NpgsqlConnectionStringBuilder? server;
    private string? throwawayName;

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        var fallback = Environment.GetEnvironmentVariable(FallbackVariable);
        if (string.IsNullOrWhiteSpace(fallback))
        {
            container = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
            await container.StartAsync();
            ConnectionString = container.GetConnectionString();
        }
        else
        {
            server = SafeServer(fallback);
            throwawayName = $"{ThrowawayPrefix}{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..48];
            await ExecuteOnServerAsync($"CREATE DATABASE \"{throwawayName}\"");
            ConnectionString = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = throwawayName }.ConnectionString;
        }

        await MigrateAllAsync();
    }

    /// <summary>Applies every module's real migrations once, as the host does at startup.</summary>
    private async Task MigrateAllAsync()
    {
        await using var services = TestServices.Build(ConnectionString);
        foreach (var database in services.GetServices<IModuleDatabase>())
        {
            await database.MigrateAsync(CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }

        if (throwawayName is not null && throwawayName.StartsWith(ThrowawayPrefix, StringComparison.Ordinal))
        {
            NpgsqlConnection.ClearAllPools();
            // Removes only the database this run created (name prefix checked above).
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS \"{throwawayName}\" WITH (FORCE)");
        }
    }

    /// <summary>The fallback may only point at a local server, and never at the work instance (ADR-0011).</summary>
    private static NpgsqlConnectionStringBuilder SafeServer(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
        if (builder.Host is not ("127.0.0.1" or "localhost") || builder.Port == 5434)
        {
            throw new InvalidOperationException($"{FallbackVariable} must point at a local non-work server (port 5434 is the work instance).");
        }

        return builder;
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(server!.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
