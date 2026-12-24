using PartnerOs.Access;
using PartnerOs.Host;
using PartnerOs.Host.Api;
using PartnerOs.Host.Environment;
using PartnerOs.Host.Health;
using PartnerOs.Host.Startup;

// Prints a hash for Auth:LocalAccount:PasswordHash. The password is read from standard input, never an argument.
if (args.Length > 0 && args[0] == "hash-password")
{
    var password = Console.ReadLine();
    if (string.IsNullOrEmpty(password))
    {
        await Console.Error.WriteLineAsync("Type the password on standard input.");
        return 2;
    }

    Console.WriteLine(AccessModule.HashPassword(password));
    return 0;
}

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddLocalAiSettings();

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
builder.Services.AddPartnerOsApi();

var app = builder.Build();
app.UseInstanceHeader();
app.MapHealth();
app.UsePartnerOsApi();

try
{
    if (args.Contains("migrate", StringComparer.Ordinal))
    {
        await app.RunMigrateCommandAsync();
        return 0;
    }

    if (args.Length > 1 && args[0] == "corrections" && args[1] == "export")
    {
        return await app.RunCorrectionsExportAsync(args[2..]);
    }

    if (args.Length > 1 && args[0] == "demo" && args[1] == "reset")
    {
        return await app.RunDemoResetAsync(args[2..]);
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
