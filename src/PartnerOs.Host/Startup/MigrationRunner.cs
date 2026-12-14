using Microsoft.Extensions.Options;
using PartnerOs.Host.Environment;
using PartnerOs.Persistence;

namespace PartnerOs.Host.Startup;

/// <summary>Applies every module's migrations, each into its own schema (ADR-0002 §2).</summary>
internal static class MigrationRunner
{
    public static async Task MigrateAllAsync(IEnumerable<IModuleDatabase> databases, ILogger logger, CancellationToken cancellationToken)
    {
        foreach (var database in databases)
        {
            HostLog.Migrating(logger, database.ModuleName, database.Schema);
            await database.MigrateAsync(cancellationToken);
        }
    }

    /// <summary>`PartnerOs.Host migrate`: guard, migrate, exit. Used by scripts and CI.</summary>
    public static async Task RunMigrateCommandAsync(this WebApplication app)
    {
        var services = app.Services;
        await services.GetRequiredService<EnvironmentGuardService>().StartAsync(CancellationToken.None);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(MigrationRunner));
        await MigrateAllAsync(services.GetServices<IModuleDatabase>(), logger, CancellationToken.None);
    }
}

/// <summary>Migrates at startup when Database:MigrateOnStartup is set (the demo default, ADR-0011).</summary>
internal sealed class MigrateOnStartupService(
    IOptions<DatabaseOptions> options, IEnumerable<IModuleDatabase> databases, ILogger<MigrateOnStartupService> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        options.Value.MigrateOnStartup
            ? MigrationRunner.MigrateAllAsync(databases, logger, cancellationToken)
            : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
