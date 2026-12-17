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

        using var embedder = EmbeddingModel.Generator(catalog, options.EmbeddingModel);
        var context = new RunContext(root, scenario, gold, services, settings, matching, provider, embedder, options);
        var runs = await RunAllAsync(context, ct);
        if (runs is null)
        {
            return 2;
        }

        var first = runs[0].Run;
        var splits = MedianOfRuns.Combine(runs.Select(r => r.Splits).ToList()).ToList();

        // The leak check covers every payload, so it is reported once, on "all" (ADR-0018 §9): the worst run counts.
        splits[^1] = splits[^1] with { Metrics = [.. splits[^1].Metrics, runs.Select(r => r.Leaks).MaxBy(l => l.Value ?? 0)!] };
        var baseline = options.Baseline is null
            ? null
            : JsonSerializer.Deserialize<EvalReport>(await File.ReadAllTextAsync(options.Baseline, ct), EvalReport.Json)?.Predictions;
        var classifierName = first.ClassifierModel + (options.Redaction ? string.Empty : ", redaction off")
            + (settings.SecondOpinion == "off" ? string.Empty : $", second opinion {settings.SecondOpinion}")
            + (runs.Count > 1 ? $", median of {runs.Count} runs" : string.Empty);
        var report = new EvalReport("s1", ranAt, first.EmbeddingModel, classifierName, splits, first.Predictions, EvalReport.Diff(first.Predictions, baseline));

        await WriteAsync(output, report, ct);
        for (var i = 0; runs.Count > 1 && i < runs.Count; i++)
        {
            var single = report with { Splits = runs[i].WithLeaks(), Predictions = runs[i].Run.Predictions, Flips = EvalReport.Diff(runs[i].Run.Predictions, baseline) };
            await WriteAsync(Path.Combine(output, $"run-{i + 1}"), single, ct);
        }

        Console.WriteLine(report.ToMarkdown());
        Console.WriteLine($"Report: {Path.GetRelativePath(root, output)}");
        return report.FailsBuild ? 1 : 0;
    }

    /// <summary>
    /// One run with the fakes; <see cref="MedianOfRuns.RealModelRuns"/> with real models unless --runs says otherwise
    /// (ADR-0007 §4). Null when a fixture got no prediction.
    /// </summary>
    private static async Task<List<ScoredRun>?> RunAllAsync(RunContext c, CancellationToken ct)
    {
        var runs = new List<ScoredRun>();
        var planned = c.Options.Runs;
        while (runs.Count < (planned ?? 1))
        {
            // Each run starts with an empty token map, as a fresh instance would; a shared map would mask in run 2
            // values first learned late in run 1, so the runs would not be repeats of one another.
            var redaction = RedactionRun.Wrap(c.Root, c.Provider, c.Options.Redaction);
            var classifier = new SignalClassifier(redaction.Client, new ClassifierPrompt(c.Services), new ClassificationValidator(c.Services), c.Settings);
            var run = await EvalPipeline.RunAsync(Path.Combine(c.Scenario, "sources"), c.Matching, c.Embedder, classifier, Name(c.Settings), ct);
            var byId = run.Predictions.ToDictionary(p => p.Id, StringComparer.Ordinal);
            var missing = c.Gold.Where(g => !byId.ContainsKey(g.Id)).Select(g => g.Id).ToList();
            if (missing.Count > 0)
            {
                await Console.Error.WriteLineAsync("No prediction for: " + string.Join(", ", missing));
                return null;
            }

            var realModels = run.EmbeddingModel != HashingEmbeddingGenerator.ModelId && c.Settings.Provider != "fake";
            planned ??= realModels ? MedianOfRuns.RealModelRuns : 1;
            var splits = Metrics.Splits.Select(s => Metrics.Score(s, c.Gold, byId, realModels)).ToList();
            runs.Add(new ScoredRun(run, splits, redaction.Leaks(Path.Combine(c.Scenario, "seeded-pii.json"))));
        }

        return runs;
    }

    private static async Task WriteAsync(string folder, EvalReport report, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "report.json"), JsonSerializer.Serialize(report, EvalReport.Json), ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "summary.md"), report.ToMarkdown(), ct);
    }

    internal static string Name(ClassifierOptions settings) => settings.Provider switch
    {
        "fake" => settings.Model,
        "claude" => $"{settings.Model} (effort {settings.Effort})",
        _ => $"{settings.Model} ({settings.EndpointName})",
    };

    private sealed record RunContext(
        string Root,
        string Scenario,
        IReadOnlyList<GoldLabel> Gold,
        IReadOnlyList<CatalogService> Services,
        ClassifierOptions Settings,
        MatchingOptions Matching,
        Microsoft.Extensions.AI.IChatClient Provider,
        Microsoft.Extensions.AI.IEmbeddingGenerator<string, Microsoft.Extensions.AI.Embedding<float>> Embedder,
        EvalOptions Options);

    private sealed record ScoredRun(PipelineRun Run, IReadOnlyList<SplitReport> Splits, Metric Leaks)
    {
        public IReadOnlyList<SplitReport> WithLeaks() => [.. Splits.SkipLast(1), Splits[^1] with { Metrics = [.. Splits[^1].Metrics, Leaks] }];
    }
}
