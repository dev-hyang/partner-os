using System.Globalization;
using System.Text.Json;
using Anthropic.Exceptions;
using Microsoft.Extensions.AI;
using PartnerOs.Eval;
using PartnerOs.Intake.Matching;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Infrastructure;

// partner-os eval (ADR-0007 §3). Exit codes: 0 = enforced gates pass, 1 = a gate failed, 2 = usage, input or API error.
var (options, usageError) = EvalOptions.Parse(args);
if (options is null)
{
    await Console.Error.WriteLineAsync(usageError);
    return 2;
}

var root = RepoRoot.Find();
var scenario = Path.Combine(root, "eval", "scenarios", "s1");
var ranAt = DateTimeOffset.UtcNow;
var output = options.Out ?? Path.Combine(root, "eval", "runs", ranAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-s1");
var matching = new MatchingOptions();
if (options.DuplicateThreshold is { } threshold)
{
    matching.DuplicateThreshold = threshold;
    matching.RelatedThreshold = Math.Min(matching.RelatedThreshold, threshold);
}

try
{
    var gold = GoldLabels.Load(Path.Combine(scenario, "labels.json"));
    var catalog = ServiceCatalog.Load(Path.Combine(scenario, "catalog.json"));
    var classifierOptions = ClassifierSetup.Options(options);
    using var chat = ClassifierSetup.Client(options, classifierOptions);
    var classifier = new SignalClassifier(chat, new ClassifierPrompt(catalog), new ClassificationValidator(catalog), classifierOptions);
    var classifierName = options.Classifier == "fake" ? FakeClassifierChatClient.ModelId : $"{classifierOptions.Model} (effort {classifierOptions.Effort})";

    var run = await EvalPipeline.RunAsync(Path.Combine(scenario, "sources"), matching, classifier, classifierName, CancellationToken.None);
    var byId = run.Predictions.ToDictionary(p => p.Id, StringComparer.Ordinal);
    var missing = gold.Where(g => !byId.ContainsKey(g.Id)).Select(g => g.Id).ToList();
    if (missing.Count > 0)
    {
        await Console.Error.WriteLineAsync("No prediction for: " + string.Join(", ", missing));
        return 2;
    }

    var splits = Metrics.Splits.Select(s => Metrics.Score(s, gold, byId)).ToList();
    var baseline = options.Baseline is null
        ? null
        : JsonSerializer.Deserialize<EvalReport>(await File.ReadAllTextAsync(options.Baseline), EvalReport.Json)?.Predictions;
    var report = new EvalReport("s1", ranAt, run.EmbeddingModel, run.ClassifierModel, splits, run.Predictions, EvalReport.Diff(run.Predictions, baseline));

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
catch (AnthropicException ex)
{
    // The type says what failed (auth, rate limit, server); the message is not echoed, it may quote request data.
    await Console.Error.WriteLineAsync($"Classifier API error: {ex.GetType().Name}. Check `ant auth status` or ANTHROPIC_API_KEY.");
    return 2;
}

internal static class ClassifierSetup
{
    public static ClassifierOptions Options(EvalOptions options)
    {
        var settings = new ClassifierOptions { Provider = options.Classifier };
        settings.Model = options.Model ?? (options.Classifier == "fake" ? FakeClassifierChatClient.ModelId : settings.Model);
        settings.Effort = options.Effort ?? settings.Effort;
        settings.Prices[FakeClassifierChatClient.ModelId] = new ModelPrice();
        return settings;
    }

    public static IChatClient Client(EvalOptions options, ClassifierOptions settings) =>
        options.Classifier == "claude" ? ClaudeChatClient.Create(settings) : new FakeClassifierChatClient();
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
