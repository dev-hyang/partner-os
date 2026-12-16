using PartnerOs.Triage.Classification;

namespace PartnerOs.Eval;

/// <summary>
/// The PRD §4 needs_human routing metrics (CR-008), with a per-reason breakdown in the notes (US-2). Starting targets
/// are reported against the hold-out split; they are not enforced because CI runs the fake classifier.
/// </summary>
internal static class NeedsHumanMetrics
{
    public static IEnumerable<Metric> Score(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var routed = pairs.Where(p => p.Predicted.Kept && p.Predicted.NeedsHuman is not null).ToList();
        yield return Rate(pairs, routed);
        yield return Justified(routed);
        yield return Caught(pairs);
        yield return SecondCalls(pairs);
    }

    /// <summary>CR-009 trial: extra calls per kept signal, and which cues picked them (information only).</summary>
    private static Metric SecondCalls(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var kept = pairs.Count(p => p.Predicted.Kept);
        var selected = pairs.Where(p => p.Predicted.SecondOpinion is not null).ToList();
        var byCue = selected.GroupBy(p => p.Predicted.SecondOpinion!).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
        var routed = selected.Count(p => p.Predicted.NeedsHuman?.StartsWith(Reasons.Disagreement, StringComparison.Ordinal) == true);
        return new Metric("second_opinion_calls", kept == 0 ? null : Round((double)selected.Count / kept), 0, GateMode.Information,
            selected.Count == 0 ? "no second calls" : $"{selected.Count} calls ({string.Join(", ", byCue)}); {routed} disagreed");
    }

    /// <summary>Headroom over the set's gold needs_human share (CR-009): the rate measures over-routing, not the mix.</summary>
    public const double RateHeadroom = 0.10;

    /// <summary>
    /// Share of kept signals sent to a human. Target (CR-009, PRD S1 v0.7 §4): at most the gold needs_human share of
    /// the same kept signals plus <see cref="RateHeadroom"/>, so the pass line moves with the set's mix.
    /// </summary>
    private static Metric Rate(List<(GoldLabel Gold, Prediction Predicted)> pairs, List<(GoldLabel Gold, Prediction Predicted)> routed)
    {
        var kept = pairs.Where(p => p.Predicted.Kept).ToList();
        var goldShare = kept.Count == 0 ? 0 : (double)kept.Count(p => p.Gold.NeedsHuman) / kept.Count;
        var byReason = routed.GroupBy(p => Code(p.Predicted)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
        var note = $"gold share {Round(goldShare)} + {RateHeadroom:0.00}; " + (routed.Count == 0 ? "none routed" : string.Join(", ", byReason));
        return new Metric("needs_human_rate", kept.Count == 0 ? null : Round((double)routed.Count / kept.Count), Round(goldShare + RateHeadroom),
            GateMode.Reported, note, LowerIsBetter: true, PassLineText: $"≤ gold + {RateHeadroom:0.00}");
    }

    /// <summary>
    /// Share of routed signals that deserved it (target ≥ 0.5): gold needs_human, or the withheld answer would have been
    /// wrong on request, type or urgency. A signal routed with no usable answer (validation_failed, refused) counts.
    /// </summary>
    private static Metric Justified(List<(GoldLabel Gold, Prediction Predicted)> routed)
    {
        var notes = routed.GroupBy(p => Code(p.Predicted)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            var wasted = g.Where(p => !Deserved(p)).Select(p => p.Gold.Id).ToList();
            return $"{g.Key} {g.Count() - wasted.Count}/{g.Count()}" + (wasted.Count == 0 ? "" : $" (would be right: {string.Join(", ", wasted)})");
        });
        return new Metric("needs_human_justified", routed.Count == 0 ? null : Round((double)routed.Count(Deserved) / routed.Count), 0.5,
            GateMode.Reported, routed.Count == 0 ? "none routed" : string.Join("; ", notes));
    }

    /// <summary>Share of gold needs_human signals that were routed (target ≥ 0.8); a dropped one counts as missed.</summary>
    private static Metric Caught(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var expected = pairs.Where(p => p.Gold.NeedsHuman).ToList();
        var caught = expected.Where(p => p.Predicted.Kept && p.Predicted.NeedsHuman is not null).ToList();
        var byReason = caught.GroupBy(p => Code(p.Predicted)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}");
        var missed = expected.Except(caught).Select(p => p.Gold.Id).ToList();
        return new Metric("needs_human_caught", expected.Count == 0 ? null : Round((double)caught.Count / expected.Count), 0.8,
            GateMode.Reported,
            expected.Count == 0 ? "no gold needs_human" : $"{caught.Count} of {expected.Count}"
                + (caught.Count == 0 ? "" : $" ({string.Join(", ", byReason)})") + (missed.Count == 0 ? "" : $"; missed: {string.Join(", ", missed)}"));
    }

    private static bool Deserved((GoldLabel Gold, Prediction Predicted) p) =>
        p.Gold.NeedsHuman || p.Predicted.Withheld is not { } answer || ClassifierMetrics.Wrong(p.Gold, answer);

    private static string Code(Prediction p) => Reasons.Code(p.NeedsHuman!);

    private static double Round(double value) => Math.Round(value, 4);
}
