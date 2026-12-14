using PartnerOs.Host;
using PartnerOs.Host.Environment;
using PartnerOs.Host.Health;
using PartnerOs.Host.Startup;

var builder = WebApplication.CreateBuilder(args);

// Instance-specific settings (ADR-0011): appsettings.Demo.json is committed; work settings live outside the repo.
var instance = Environment.GetEnvironmentVariable(EnvironmentGuard.VariableName);
if (!string.IsNullOrWhiteSpace(instance))
{
    builder.Configuration
        .AddJsonFile($"appsettings.{instance}.json", optional: true)
        .AddJsonFile($"appsettings.{instance}.local.json", optional: true)
        .AddEnvironmentVariables();
}

builder.Services.AddPartnerOsHost(builder.Configuration);

var app = builder.Build();
app.UseInstanceHeader();
app.MapHealth();

try
{
    if (args.Contains("migrate", StringComparer.Ordinal))
    {
        await app.RunMigrateCommandAsync();
        return 0;
    }

    if (args.Length > 0 && args[0] == "scan")
    {
        return await app.RunScanCommandAsync(args[1..]);
    }

    await app.RunAsync();
    return 0;
}
catch (EnvironmentGuardException ex)
{
    await Console.Error.WriteLineAsync($"Partner OS refused to start: {ex.Message}");
    return 2;
}

/// <summary>Entry point; public so WebApplicationFactory can host it in tests.</summary>
#pragma warning disable CA1515 // Must be public for WebApplicationFactory<Program>.
public partial class Program;
#pragma warning restore CA1515
