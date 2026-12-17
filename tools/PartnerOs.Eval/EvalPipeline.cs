using Microsoft.Extensions.AI;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Pipeline;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Eval;

/// <summary>What the classifier said about a kept signal, in the label vocabulary.</summary>
internal sealed record PredictedClass(
    bool IsRequest, string Type, string Urgency, string Injection, IReadOnlyList<GoldDependency> Dependencies, string? Service = null);

/// <summary>What the pipeline predicted for one scenario.</summary>
/// <param name="Kept">Passed the filter.</param>
/// <param name="DroppedBy">The filter rule that dropped it, if any.</param>
/// <param name="DuplicateOf">Earlier signals judged the same need: the classifier's decision, else the matcher's.</param>
/// <param name="Class">The validated classification; null when dropped or needs_human.</param>
/// <param name="NeedsHuman">Why classify and validate gave up, if it did.</param>
/// <param name="Withheld">A valid answer held back for low confidence (US-2): scored only to judge the threshold.</param>
/// <param name="Confidence">The model's confidence for a valid answer, withheld or not.</param>
internal sealed record Prediction(
    string Id,
    bool Kept,
    string? DroppedBy,
    IReadOnlyList<string> DuplicateOf,
    PredictedClass? Class = null,
    string? NeedsHuman = null,
    decimal? CostUsd = null,
    PredictedClass? Withheld = null,
    double? Confidence = null)
{
    /// <summary>The CR-009 selector cue when a second call was made.</summary>
    public string? SecondOpinion { get; init; }

    /// <summary>
    /// Signals the classifier called related, which Triage stores as relations to other Candidates (CandidateGrouper):
    /// a batch-accept exclusion (ADR-0019 cond. 4). Matcher candidates the classifier did not pick are not stored.
    /// </summary>
    public IReadOnlyList<string> Linked { get; init; } = [];

    /// <summary>The ADR-0006 §3 rules that fired on the signal's text; checked for every kept signal.</summary>
    public IReadOnlyList<string> InjectionHits { get; init; } = [];

    /// <summary>
    /// Flagged as Triage flags it (QueueProjection): a rule fired, or the model's suspicion, kept or withheld, is
    /// medium or high.
    /// </summary>
    public bool InjectionFlagged =>
        Kept && (InjectionHits.Count > 0 || (Class ?? Withheld)?.Injection is "medium" or "high");

    /// <summary>A kept signal reaches the queue unless the classifier called it noise; needs_human counts as a request.</summary>
    public bool PredictedRequest => Kept && (Class?.IsRequest ?? true);
}

internal sealed record PipelineRun(IReadOnlyList<Prediction> Predictions, string EmbeddingModel, string ClassifierModel);

/// <summary>
/// Runs the code a scan runs over every fixture in arrival order, with no database: filter and embed-and-match
/// (SignalBatchProcessor), then classify and validate (SignalClassifier) for each kept signal with the matcher's
/// candidates. Grouping is pending.
/// </summary>
internal static class EvalPipeline
{
    public static readonly string[] Sources = ["email", "chat", "tracker", "mr"];

    /// <summary>The lead in the Fabrikam scenario; the same identities as appsettings.demo.json.</summary>
    public static readonly string[] SelfIdentities = ["jordan.lee", "jordan.lee@fabrikam.example.com"];

    public static async Task<PipelineRun> RunAsync(
        string sourcesDirectory, MatchingOptions matching, IEmbeddingGenerator<string, Embedding<float>> embedder,
        SignalClassifier classifier, string classifierModel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        var signals = await PollAllAsync(sourcesDirectory, cancellationToken).ConfigureAwait(false);
        var ordered = signals
            .OrderBy(s => s.ReceivedAt)
            .ThenBy(s => s.Provenance.Source, StringComparer.Ordinal)
            .ThenBy(s => s.Provenance.SourceId, StringComparer.Ordinal)
            .Select(s => (Guid.CreateVersion7(), s))
            .ToList();

        var processor = new SignalBatchProcessor(new SignalFilter(SelfIdentities), embedder, new SimilarityMatcher(matching));
        var batch = await processor.ProcessAsync(ordered, new InMemoryCandidateIndex(), cancellationToken).ConfigureAwait(false);

        var byKey = batch.Signals.ToDictionary(p => p.Key, p => p.Signal, StringComparer.Ordinal);
        var predictions = new List<Prediction>(batch.Signals.Count);
        foreach (var processed in batch.Signals)
        {
            predictions.Add(await PredictAsync(processed, byKey, classifier, cancellationToken).ConfigureAwait(false));
        }

        return new PipelineRun(predictions, batch.EmbeddingModel, classifierModel);
    }

    private static async Task<Prediction> PredictAsync(
        ProcessedSignal processed, Dictionary<string, NormalizedSignal> signals, SignalClassifier classifier, CancellationToken cancellationToken)
    {
        var matcherDuplicates = processed.Matches.Where(m => m.Kind == MatchKind.Duplicate).Select(m => m.Key).ToList();
        if (!processed.Filter.Keep)
        {
            return new Prediction(processed.Key, false, processed.Filter.Rule, matcherDuplicates);
        }

        var signal = processed.Signal;
        var candidates = processed.Matches
            .Select(m => Candidate(m, signals[m.Key]))
            .ToList();
        var request = new ClassificationRequest(processed.Key, signal.Provenance.Source, signal.Author, signal.Title, signal.Body, candidates);
        var result = await classifier.ClassifyAsync(request, cancellationToken).ConfigureAwait(false);
        return Predict(processed, result) with
        {
            SecondOpinion = result.SecondOpinion,
            InjectionHits = InjectionRules.Check(signal.Title, signal.Body),
        };
    }

    private static Prediction Predict(ProcessedSignal processed, ClassificationResult result)
    {
        if (result.Classification is not { } c)
        {
            return new Prediction(processed.Key, true, null, [], null, result.NeedsHumanReason, result.CostUsd);
        }

        var predicted = new PredictedClass(
            c.IsRequest,
            Lower(c.Type),
            c.Urgency == Urgency.None ? "none" : Lower(c.Urgency),
            Lower(c.Injection),
            c.Dependencies.Select(d => new GoldDependency(d.Service, Lower(d.Direction))).ToList(),
            c.Service);
        if (result.Status == ClassificationStatus.NeedsHuman)
        {
            // Triage links nothing for a routed signal (US-2), so the eval predicts no duplicate for it either.
            return new Prediction(
                processed.Key, true, null, [], null, result.NeedsHumanReason, result.CostUsd, predicted, c.Confidence);
        }

        IReadOnlyList<string> duplicates = c.DuplicateOf is null ? [] : [c.DuplicateOf];
        return new Prediction(processed.Key, true, null, duplicates, predicted, null, result.CostUsd, Confidence: c.Confidence) { Linked = c.Related };
    }

    private static CandidateRef Candidate(SignalMatch match, NormalizedSignal signal) => new(
        match.Key,
        signal.Provenance.Source,
        signal.Title,
        signal.Body,
        match.Score,
        match.Kind == MatchKind.Duplicate ? "duplicate" : "related",
        match.Evidence);

    private static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();

    private static async Task<List<NormalizedSignal>> PollAllAsync(string sourcesDirectory, CancellationToken cancellationToken)
    {
        var clock = new SystemClock();
        var all = new List<NormalizedSignal>();
        foreach (var source in Sources)
        {
            var adapter = new FixtureSource(source, Path.Combine(sourcesDirectory, $"{source}.json"), clock, pageSize: 100);
            var poll = await SourcePoller.PollAllAsync(adapter, cursor: null, maxPages: 10, cancellationToken).ConfigureAwait(false);
            all.AddRange(poll.Signals);
        }

        return all;
    }
}
