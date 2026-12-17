using System.Text.Json;
using PartnerOs.Host.Environment;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Host.Startup;

/// <summary>
/// `PartnerOs.Host corrections export [--out file]`: writes the workspace's corrections as JSON lines of labeled
/// examples (ADR-0019 §5). Signal keys and codes only. Exit 0 = written, 2 = refused path or bad arguments.
/// </summary>
internal static class CorrectionsCommand
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<int> RunCorrectionsExportAsync(this WebApplication app, IReadOnlyList<string> args)
    {
        var services = app.Services;
        await services.GetRequiredService<EnvironmentGuardService>().StartAsync(CancellationToken.None);
        if (!EnvironmentGuard.TryParse(app.Configuration[EnvironmentGuard.VariableName], out var kind) || !TryOut(args, out var requested))
        {
            await Console.Error.WriteLineAsync("Usage: PartnerOs.Host corrections export [--out <file.jsonl>]");
            return 2;
        }

        var path = Path.GetFullPath(requested ?? CorrectionExportPath.Default(
            kind, System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            CorrectionExportPath.RepositoryOf(Directory.GetCurrentDirectory()), DateTimeOffset.UtcNow));
        if (CorrectionExportPath.Problem(kind, path) is { } problem)
        {
            await Console.Error.WriteLineAsync("Refused: " + problem);
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var examples = await scope.ServiceProvider.GetRequiredService<ICorrectionSource>().ReadAsync(Workspaces.Default, CancellationToken.None);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using (var file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
        {
            foreach (var example in examples)
            {
                await file.WriteLineAsync(JsonSerializer.Serialize(example, Json));
            }
        }

        Console.WriteLine($"exported {examples.Count} corrections to {path}");
        return 0;
    }

    private static bool TryOut(IReadOnlyList<string> args, out string? path)
    {
        path = null;
        if (args.Count == 0)
        {
            return true;
        }

        if (args.Count == 2 && args[0] == "--out" && !string.IsNullOrWhiteSpace(args[1]))
        {
            path = args[1];
            return true;
        }

        return false;
    }
}
