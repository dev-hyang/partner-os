using System.Globalization;

namespace PartnerOs.Eval;

/// <summary>
/// How the per-model batch-accept threshold is set (ADR-0019 condition 4): among signals that would pass every
/// batch-accept exclusion, precision of "type, urgency and service all correct" at each confidence threshold. The value
/// is the lowest threshold with precision ≥ 0.95 over at least 15 Candidates, or none. Information only: the catalog
/// value is set by hand from dev and confirmed on hold-out with the median of 3 runs.
/// </summary>
internal static class BatchAcceptCurve
{
    public const double Precision = 0.95;
    public const int MinCount = 15;

    public static Metric Score(IReadOnlyList<GoldLabel> labels, IReadOnlyDictionary<string, Prediction> predictions)
    {
        var pointedAt = predictions.Values.SelectMany(p => p.DuplicateOf).ToHashSet(StringComparer.Ordinal);
        var rows = labels
            .Select(g => (Gold: g, Predicted: predictions[g.Id]))
            .Where(r => Qualifies(r.Predicted, pointedAt))
            .Select(r => (Confidence: r.Predicted.Confidence!.Value, Correct: Correct(r.Gold, r.Predicted.Class!)))
            .ToList();
        var steps = rows.Select(r => r.Confidence).Distinct().OrderDescending()
            .Select(t => (Threshold: t, Count: rows.Count(r => r.Confidence >= t), Right: rows.Count(r => r.Confidence >= t && r.Correct)))
            .ToList();
        var chosen = steps.Where(s => s.Count >= MinCount && (double)s.Right / s.Count >= Precision).Select(s => (double?)s.Threshold).LastOrDefault();
        var note = steps.Count == 0 ? "no signal passes the exclusions"
            : string.Join("; ", steps.Select(s => string.Create(CultureInfo.InvariantCulture, $"≥{s.Threshold:0.00}: {s.Right}/{s.Count} ({(double)s.Right / s.Count:0.000})")));
        return new Metric("batch_accept_from", chosen, Precision, GateMode.Information, note);
    }

    /// <summary>Mirrors BatchRules: classified as a request, no injection suspicion, not grouped and not linked.</summary>
    private static bool Qualifies(Prediction p, HashSet<string> pointedAt) =>
        p is { Kept: true, NeedsHuman: null, Confidence: not null, Class: { IsRequest: true, Injection: "none" } }
        && p.DuplicateOf.Count == 0 && p.Linked.Count == 0 && !pointedAt.Contains(p.Id);

    private static bool Correct(GoldLabel gold, PredictedClass predicted) =>
        gold.IsRequest && gold.Type == predicted.Type && gold.Urgency == predicted.Urgency && gold.Service == predicted.Service;
}
