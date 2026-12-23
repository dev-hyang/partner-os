using Microsoft.Extensions.Options;
using PartnerOs.Host.Environment;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence;

namespace PartnerOs.Host.Startup;

/// <summary>
/// `PartnerOs.Host demo reset --database name`: empties every module's tables and scans the fixtures again, so the
/// demo is back at its seed (ADR-0011 §1). The name must be typed and must match the configured database. Stop the
/// running host first. Exit 0 = reset, 1 = the seed scan failed, 2 = refused.
/// </summary>
internal static class DemoResetCommand
{
    public static async Task<int> RunDemoResetAsync(this WebApplication app, IReadOnlyList<string> args)
    {
        var services = app.Services;
        await services.GetRequiredService<EnvironmentGuardService>().StartAsync(CancellationToken.None);
        var target = services.GetRequiredService<IOptions<DatabaseOptions>>().Value.Database;
        if (Problem(app.Configuration[EnvironmentGuard.VariableName], target, args) is { } problem)
        {
            return await RefuseAsync(problem);
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DemoResetCommand));
        var databases = services.GetServices<IModuleDatabase>().ToList();
        if (await HasRealSignalsAsync(services))
        {
            return await RefuseAsync($"'{target}' holds signals from a real source, so it is not a demo database.");
        }

        await MigrationRunner.MigrateAllAsync(databases, logger, CancellationToken.None);
        foreach (var database in databases)
        {
            await database.ClearAsync(CancellationToken.None);
        }

        Console.WriteLine($"cleared {databases.Count} modules in {target}; anyone signed in must sign in again");
        return await app.RunScanCommandAsync([]);
    }

    /// <summary>Why the reset must not run, or null. The real-signal check needs the database and comes after this.</summary>
    internal static string? Problem(string? environment, string? target, IReadOnlyList<string> args)
    {
        if (!EnvironmentGuard.TryParse(environment, out var kind) || kind != InstanceKind.Demo)
        {
            return $"only a demo instance can be reset ({EnvironmentGuard.VariableName}=demo).";
        }

        if (args.Count != 2 || args[0] != "--database")
        {
            return "name the database to empty: PartnerOs.Host demo reset --database <name>";
        }

        return string.Equals(args[1], target, StringComparison.Ordinal)
            ? null
            : $"this instance is configured for '{target}', not '{args[1]}'.";
    }

    private static async Task<bool> HasRealSignalsAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIntakeSeedProbe>().HasRealSignalsAsync(CancellationToken.None);
    }

    private static async Task<int> RefuseAsync(string problem)
    {
        await Console.Error.WriteLineAsync("Refused: " + problem);
        return 2;
    }
}
