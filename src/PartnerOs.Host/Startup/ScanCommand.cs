using System.Globalization;
using OpenTelemetry.Trace;
using PartnerOs.Host.Environment;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Host.Startup;

/// <summary>
/// `PartnerOs.Host scan [source ...]`: a manual scan from the command line, through the same executor and run log
/// as "Scan now" (ADR-0009 §4). Prints counts only, never signal text. Exit 0 = succeeded or skipped, 1 = otherwise.
/// </summary>
internal static class ScanCommand
{
    public static async Task<int> RunScanCommandAsync(this WebApplication app, IReadOnlyList<string> sources)
    {
        var services = app.Services;
        await services.GetRequiredService<EnvironmentGuardService>().StartAsync(CancellationToken.None);

        // Hosted services do not start in this command; building the tracer provider turns tracing on.
        var tracing = services.GetService<TracerProvider>();

        await using var scope = services.CreateAsyncScope();
        var scans = scope.ServiceProvider.GetRequiredService<IScanService>();
        var summary = await scans.RunAsync(new ScanNowRequest(Workspaces.Default, sources), CancellationToken.None);

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"run {summary.RunId} {summary.Status} tokens={summary.Tokens} cost_usd={summary.CostUsd:0.######}"));
        foreach (var s in summary.Sources)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {s.Source,-8} {s.Status,-9} fetched={s.Fetched} filtered={s.Filtered} new={s.New} duplicates={s.Duplicates} needs_human={s.NeedsHuman} retries={s.Retries} {s.Error}"));
        }

        tracing?.ForceFlush();
        return summary.Status is "succeeded" or "skipped" ? 0 : 1;
    }
}
