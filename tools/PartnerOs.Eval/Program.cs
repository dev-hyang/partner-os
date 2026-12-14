using System.Globalization;
using System.Text.Json;
using PartnerOs.Eval;
using PartnerOs.Intake.Matching;

// partner-os eval (ADR-0007 §3). Exit codes: 0 = enforced gates pass, 1 = a gate failed, 2 = usage or input error.
//   dotnet run --project tools/PartnerOs.Eval -- s1 [--out <dir>] [--baseline <report.json>] [--duplicate-threshold <0..1>]
if (args.Length == 0 || args[0] != "s1")
{
    await Console.Error.WriteLineAsync("Usage: PartnerOs.Eval s1 [--out <dir>] [--baseline <report.json>] [--duplicate-threshold <0..1>]");
    return 2;
}

var root = RepoRoot.Find();
var scenario = Path.Combine(root, "eval", "scenarios", "s1");
var ranAt = DateTimeOffset.UtcNow;
var output = Option(args, "--out")
    ?? Path.Combine(root, "eval", "runs", ranAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-s1");
var baselinePath = Option(args, "--baseline");
var matching = new MatchingOptions();
if (Option(args, "--duplicate-threshold") is { } threshold)
{
    if (!double.TryParse(threshold, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value is < 0 or > 1)
    {
        await Console.Error.WriteLineAsync("--duplicate-threshold must be a number between 0 and 1.");
        return 2;
    }

    matching.DuplicateThreshold = value;
    matching.RelatedThreshold = Math.Min(matching.RelatedThreshold, value);
}

try
{
    var gold = GoldLabels.Load(Path.Combine(scenario, "labels.json"));
    var (predictions, model) = await EvalPipeline.RunAsync(Path.Combine(scenario, "sources"), matching, CancellationToken.None);
    var byId = predictions.ToDictionary(p => p.Id, StringComparer.Ordinal);
    var missing = gold.Where(g => !byId.ContainsKey(g.Id)).Select(g => g.Id).ToList();
    if (missing.Count > 0)
    {
        await Console.Error.WriteLineAsync("No prediction for: " + string.Join(", ", missing));
        return 2;
    }

    var splits = Metrics.Splits.Select(s => Metrics.Score(s, gold, byId)).ToList();
    var baseline = baselinePath is null
        ? null
        : JsonSerializer.Deserialize<EvalReport>(await File.ReadAllTextAsync(baselinePath), EvalReport.Json)?.Predictions;
    var report = new EvalReport("s1", ranAt, model, splits, predictions, EvalReport.Diff(predictions, baseline));

    Directory.CreateDirectory(output);
    await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, EvalReport.Json));
    var summary = report.ToMarkdown();
    await File.WriteAllTextAsync(Path.Combine(output, "summary.md"), summary);

    Console.WriteLine(summary);
    Console.WriteLine($"Report: {Path.GetRelativePath(root, output)}");
    return report.FailsBuild ? 1 : 0;
}
catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or KeyNotFoundException)
{
    await Console.Error.WriteLineAsync($"Eval input error: {ex.GetType().Name}: {ex.Message}");
    return 2;
}

static string? Option(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

internal static class RepoRoot
{
    public static string Find()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PartnerOs.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Run from inside the repository (PartnerOs.slnx not found).");
    }
}
