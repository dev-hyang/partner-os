using System.Globalization;
using System.Text.Json;
using PartnerOs.Intake.Matching;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Eval;

/// <summary><c>eval s1</c>: the golden suite (ADR-0007 §3) with the catalog's classifier model.</summary>
internal static class S1Command
{
    public static async Task<int> RunAsync(string root, EvalOptions options, ModelCatalogOptions catalog, CancellationToken ct)
    {
        var scenario = Path.Combine(root, "eval", "scenarios", "s1");
        var ranAt = DateTimeOffset.UtcNow;
        var output = options.Out ?? Path.Combine(root, "eval", "runs", ranAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-s1");
        var matching = new MatchingOptions();
        if (options.DuplicateThreshold is { } threshold)
        {
            matching.DuplicateThreshold = threshold;
            matching.RelatedThreshold = Math.Min(matching.RelatedThreshold, threshold);
        }

        var gold = GoldLabels.Load(Path.Combine(scenario, "labels.json"));
        var services = ServiceCatalog.Load(Path.Combine(scenario, "catalog.json"));
        var settings = ClassifierModel.Options(catalog, options.Model, options.Effort);
        settings.SecondOpinion = options.SecondOpinion ?? settings.SecondOpinion;
        using var provider = ClassifierModel.Client(settings);
        var redaction = RedactionRun.Wrap(root, provider, options.Redaction);
        var classifier = new SignalClassifier(redaction.Client, new ClassifierPrompt(services), new ClassificationValidator(services), settings);

        using var embedder = EmbeddingModel.Generator(catalog, options.EmbeddingModel);
        var run = await EvalPipeline.RunAsync(Path.Combine(scenario, "sources"), matching, embedder, classifier, Name(settings), ct);
        var byId = run.Predictions.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var missing = gold.Where(g => !byId.ContainsKey(g.Id)).Select(g => g.Id).ToList();
        if (missing.Count > 0)
        {
            await Console.Error.WriteLineAsync("No prediction for: " + string.Join(", ", missing));
            return 2;
        }

        var realModels = run.EmbeddingModel != HashingEmbeddingGenerator.ModelId && settings.Provider != "fake";
        var splits = Metrics.Splits.Select(s => Metrics.Score(s, gold, byId, realModels)).ToList();

        // The leak check covers every payload of the run, so it is reported once, on "all" (ADR-0018 §9).
        var leaks = redaction.Leaks(Path.Combine(scenario, "seeded-pii.json"));
        splits[^1] = splits[^1] with { Metrics = [.. splits[^1].Metrics, leaks] };
        var baseline = options.Baseline is null
            ? null
            : JsonSerializer.Deserialize<EvalReport>(await File.ReadAllTextAsync(options.Baseline, ct), EvalReport.Json)?.Predictions;
        var classifierName = run.ClassifierModel + (redaction.Enabled ? string.Empty : ", redaction off")
            + (settings.SecondOpinion == "off" ? string.Empty : $", second opinion {settings.SecondOpinion}");
        var report = new EvalReport("s1", ranAt, run.EmbeddingModel, classifierName, splits, run.Predictions, EvalReport.Diff(run.Predictions, baseline));

        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, EvalReport.Json), ct);
        var summary = report.ToMarkdown();
        await File.WriteAllTextAsync(Path.Combine(output, "summary.md"), summary, ct);

        Console.WriteLine(summary);
        Console.WriteLine($"Report: {Path.GetRelativePath(root, output)}");
        return report.FailsBuild ? 1 : 0;
    }

    internal static string Name(ClassifierOptions settings) => settings.Provider switch
    {
        "fake" => settings.Model,
        "claude" => $"{settings.Model} (effort {settings.Effort})",
        _ => $"{settings.Model} ({settings.EndpointName})",
    };
}
