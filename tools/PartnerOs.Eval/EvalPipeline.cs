using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Pipeline;
using PartnerOs.SharedKernel;

namespace PartnerOs.Eval;

/// <summary>What the pipeline predicted for one scenario.</summary>
/// <param name="Kept">Passed the filter; until the classifier exists, "kept" is the request prediction.</param>
/// <param name="DroppedBy">The filter rule that dropped it, if any.</param>
/// <param name="DuplicateOf">Earlier signals the matcher proposed as the same need.</param>
internal sealed record Prediction(string Id, bool Kept, string? DroppedBy, IReadOnlyList<string> DuplicateOf);

/// <summary>
/// Runs the same filter and embed-and-match code a scan runs (SignalBatchProcessor) over every fixture, in arrival
/// order, with no database. Steps that do not exist yet (classify, validate, group) are reported as pending.
/// </summary>
internal static class EvalPipeline
{
    public static readonly string[] Sources = ["email", "chat", "tracker", "mr"];

    /// <summary>The lead in the Fabrikam scenario; the same identities as appsettings.demo.json.</summary>
    public static readonly string[] SelfIdentities = ["jordan.lee", "jordan.lee@fabrikam.example.com"];

    public static async Task<(IReadOnlyList<Prediction> Predictions, string Model)> RunAsync(
        string sourcesDirectory, MatchingOptions matching, CancellationToken cancellationToken)
    {
        var signals = await PollAllAsync(sourcesDirectory, cancellationToken).ConfigureAwait(false);
        var ordered = signals
            .OrderBy(s => s.ReceivedAt)
            .ThenBy(s => s.Provenance.Source, StringComparer.Ordinal)
            .ThenBy(s => s.Provenance.SourceId, StringComparer.Ordinal)
            .Select(s => (Guid.CreateVersion7(), s))
            .ToList();

        using var embedder = new HashingEmbeddingGenerator();
        var processor = new SignalBatchProcessor(new SignalFilter(SelfIdentities), embedder, new SimilarityMatcher(matching));
        var batch = await processor.ProcessAsync(ordered, new InMemoryCandidateIndex(), cancellationToken).ConfigureAwait(false);

        var predictions = batch.Signals
            .Select(p => new Prediction(
                p.Key,
                p.Filter.Keep,
                p.Filter.Rule,
                p.Matches.Where(m => m.Kind == MatchKind.Duplicate).Select(m => m.Key).ToList()))
            .ToList();
        return (predictions, batch.EmbeddingModel);
    }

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
