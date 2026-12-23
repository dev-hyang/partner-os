using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;
using PartnerOs.Intake.Persistence;
using PartnerOs.Persistence;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>What the demo reset relies on (ADR-0011 §1): clear, then scan, gives the same demo; real signals are noticed.</summary>
[Trait("Category", "Integration")]
public sealed class DemoResetTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clearing_empties_every_table_and_a_new_scan_brings_the_seed_back()
    {
        var connection = await db.CreateSeparateAsync();
        await using var services = TestServices.BuildWithSources(connection);

        var first = await ScanAsync(services);
        Assert.NotEmpty(await FilledTablesAsync(connection));
        foreach (var database in services.GetServices<IModuleDatabase>())
        {
            await database.ClearAsync(Ct);
        }

        Assert.Empty(await FilledTablesAsync(connection));
        var second = await ScanAsync(services);

        Assert.Equal("succeeded", second.Status);
        Assert.Equal(Counts(first), Counts(second));
        Assert.True(second.Sources.Sum(s => s.New) > 0);
    }

    [Fact]
    public async Task A_signal_from_a_real_source_is_noticed()
    {
        await using var services = TestServices.Build(await db.CreateSeparateAsync());
        await using var scope = services.CreateAsyncScope();
        var probe = scope.ServiceProvider.GetRequiredService<IIntakeSeedProbe>();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();

        await AddAsync(context, "fixture-1", SignalOrigins.Fixture);
        Assert.False(await probe.HasRealSignalsAsync(Ct));
        await AddAsync(context, "real-1", "mcp");

        Assert.True(await probe.HasRealSignalsAsync(Ct));
    }

    private static async Task AddAsync(IntakeDbContext context, string id, string origin)
    {
        var at = DateTimeOffset.UtcNow;
        context.Signals.Add(Signal.From(
            new NormalizedSignal(new SourceProvenance("email", id, "1", new Uri($"fixture://email/{id}"), at, origin), "a@example.com", at, "t", "b", new Dictionary<string, string>()),
            Workspaces.Default));
        await context.SaveChangesAsync(Ct);
    }

    private static IEnumerable<(string, int, int, int)> Counts(ScanRunSummary run) =>
        run.Sources.OrderBy(s => s.Source, StringComparer.Ordinal).Select(s => (s.Source, s.Fetched, s.New, s.NeedsHuman));

    private static async Task<ScanRunSummary> ScanAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IScanService>().RunAsync(new ScanNowRequest(Workspaces.Default, []), Ct);
    }

    /// <summary>Asks the catalog, not the EF model, so a table the model does not map would be found too.</summary>
    private static async Task<List<string>> FilledTablesAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var list = new NpgsqlCommand(
            """
            select format('%I.%I', schemaname, tablename) from pg_tables
            where schemaname not in ('pg_catalog', 'information_schema') and tablename <> '__ef_migrations_history'
            """, connection);
        var tables = new List<string>();
        await using (var reader = await list.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var filled = new List<string>();
        foreach (var table in tables)
        {
            await using var any = new NpgsqlCommand($"select exists (select 1 from {table})", connection);
            if ((bool)(await any.ExecuteScalarAsync(Ct))!)
            {
                filled.Add(table);
            }
        }

        return filled;
    }
}
