using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Persistence;
using PartnerOs.Intake.Persistence;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class MigrationTests(PostgresFixture db)
{
    public static readonly TheoryData<string, string> ExpectedTables = new()
    {
        { "intake", "signals" },
        { "triage", "candidates" },
        { "scheduling", "scan_schedules" },
        { "scheduling", "scan_runs" },
        { "scheduling", "scan_run_sources" },
        { "scheduling", "scan_run_events" },
        { "access", "members" },
        { "access", "settings_versions" },
        { "audit", "audit_events" },
    };

    [Theory]
    [MemberData(nameof(ExpectedTables))]
    public async Task Each_entity_lives_in_its_module_schema(string schema, string table)
    {
        Assert.True(await TableExistsAsync(schema, table));
    }

    [Theory]
    [InlineData("intake")]
    [InlineData("triage")]
    [InlineData("scheduling")]
    [InlineData("access")]
    [InlineData("audit")]
    public async Task Each_module_has_its_own_outbox_and_migration_history(string schema)
    {
        Assert.True(await TableExistsAsync(schema, "outbox_messages"));
        Assert.True(await TableExistsAsync(schema, "__ef_migrations_history"));
    }

    [Fact]
    public async Task Migrations_match_the_models_and_nothing_is_pending()
    {
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<IntakeDbContext>(),
            scope.ServiceProvider.GetRequiredService<TriageDbContext>(),
            scope.ServiceProvider.GetRequiredService<SchedulingDbContext>(),
            scope.ServiceProvider.GetRequiredService<AccessDbContext>(),
            scope.ServiceProvider.GetRequiredService<AuditDbContext>(),
        ];

        foreach (var context in contexts)
        {
            Assert.False(context.Database.HasPendingModelChanges(), $"{context.GetType().Name} has model changes without a migration.");
            Assert.Empty(await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
        }
    }

    private async Task<bool> TableExistsAsync(string schema, string table)
    {
        await using var connection = new NpgsqlConnection(db.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = @s AND table_name = @t)", connection);
        command.Parameters.AddWithValue("s", schema);
        command.Parameters.AddWithValue("t", table);
        return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
