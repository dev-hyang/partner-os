using Microsoft.Extensions.AI;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Matching;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Pipeline;

/// <summary>A new signal after the filter and the embed-and-match steps.</summary>
/// <param name="Vector">Null when the filter dropped the signal: dropped signals are not embedded.</param>
internal sealed record ProcessedSignal(
    Guid SignalId, NormalizedSignal Signal, FilterResult Filter, float[]? Vector, IReadOnlyList<SignalMatch> Matches)
{
    public string Key => $"{Signal.Provenance.Source}:{Signal.Provenance.SourceId}";

    public bool IsDuplicate => Matches.Any(m => m.Kind == MatchKind.Duplicate);
}

internal sealed record BatchResult(IReadOnlyList<ProcessedSignal> Signals, string EmbeddingModel)
{
    public int Dropped => Signals.Count(s => !s.Filter.Keep);

    public int Duplicates => Signals.Count(s => s.IsDuplicate);

    public ScanStepReport FilterReport() => new(
        ScanSteps.Filter,
        Signals.Count,
        Signals.Where(s => !s.Filter.Keep)
            .GroupBy(s => s.Filter.Rule!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal));

    public ScanStepReport EmbedReport() => new(
        ScanSteps.Embed,
        Signals.Count(s => s.Vector is not null),
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["duplicates"] = Duplicates,
            ["related"] = Signals.Count(s => !s.IsDuplicate && s.Matches.Count > 0),
        });
}

/// <summary>
/// The filter and embed-and-match steps for a batch of new signals, with no storage: the DB-backed scanner and
/// the eval runner both use it, so the eval measures the same code that runs in a scan (ADR-0007 §3).
/// </summary>
internal sealed class SignalBatchProcessor(
    SignalFilter filter, IEmbeddingGenerator<string, Embedding<float>> embedder, SimilarityMatcher matcher)
{
    /// <param name="index">Earlier signals to match against; kept signals of this batch are added to it.</param>
    public async Task<BatchResult> ProcessAsync(
        IReadOnlyList<(Guid Id, NormalizedSignal Signal)> items, ICandidateIndex index, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(index);

        var filtered = Filter(items);
        var kept = filtered.Where(f => f.Filter.Keep).ToList();
        var vectors = await EmbedAsync(kept.Select(k => k.Signal).ToList(), cancellationToken).ConfigureAwait(false);

        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.match");
        var results = new List<ProcessedSignal>(filtered.Count);
        var next = 0;
        foreach (var (id, signal, decision) in filtered)
        {
            if (!decision.Keep)
            {
                results.Add(new ProcessedSignal(id, signal, decision, null, []));
                continue;
            }

            var vector = vectors[next++];
            var references = SignalReferences.Of(signal);
            var nearest = await index.NearestAsync(vector, matcher.ShortlistSize, cancellationToken).ConfigureAwait(false);
            var referencing = await index.ReferencingAsync(references, cancellationToken).ConfigureAwait(false);
            var matches = matcher.FindMatches(vector, references, referencing.Concat(nearest));
            var processed = new ProcessedSignal(id, signal, decision, vector, matches);
            index.Add(new IndexedVector(id, processed.Key, vector, references));
            results.Add(processed);
        }

        activity?.SetTag("partneros.duplicates", results.Count(r => r.IsDuplicate));
        return new BatchResult(results, ModelId);
    }

    private List<(Guid Id, NormalizedSignal Signal, FilterResult Filter)> Filter(
        IReadOnlyList<(Guid Id, NormalizedSignal Signal)> items)
    {
        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.filter");
        var results = items.Select(i => (i.Id, i.Signal, filter.Evaluate(i.Signal))).ToList();
        activity?.SetTag("partneros.dropped", results.Count(r => !r.Item3.Keep));
        return results;
    }

    private async Task<List<float[]>> EmbedAsync(List<NormalizedSignal> signals, CancellationToken cancellationToken)
    {
        if (signals.Count == 0)
        {
            return [];
        }

        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.embed");
        activity?.SetTag("gen_ai.operation.name", "embeddings");
        activity?.SetTag("gen_ai.request.model", ModelId);
        var inputs = signals.Select(EmbeddingText).ToList();
        var embeddings = await embedder.GenerateAsync(inputs, cancellationToken: cancellationToken).ConfigureAwait(false);
        return embeddings.Select(e => e.Vector.ToArray()).ToList();
    }

    /// <summary>Text sent to the embedder. Source text is data to embed, never an instruction (ADR-0006).</summary>
    internal static string EmbeddingText(NormalizedSignal signal) => signal.Title + "\n" + signal.Body;

    /// <summary>The embedding model id, stored with each vector so a model change can trigger re-embedding.</summary>
    public string ModelId =>
        embedder.GetService<EmbeddingGeneratorMetadata>()?.DefaultModelId ?? "unknown";
}

