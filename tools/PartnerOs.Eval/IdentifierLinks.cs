namespace PartnerOs.Eval;

/// <summary>
/// Named check for the ADR-0008 §2 lexical channel: pairs whose only common ground is an exact identifier
/// (<c>identifierLink</c> in labels.json) must end up in one predicted group. Kept separate from the dedupe F1 so the
/// channel stays tested after G10 folded into G3 (2026-12-17). Enforced with real models, like the dedupe gate.
/// </summary>
internal static class IdentifierLinks
{
    public static Metric Score(IReadOnlyList<GoldLabel> labels, IReadOnlyDictionary<string, Prediction> predictions, bool realModels)
    {
        var pairs = labels
            .Where(l => l.IdentifierLink is not null && string.CompareOrdinal(l.Id, l.IdentifierLink) < 0)
            .Select(l => (l.Id, Other: l.IdentifierLink!))
            .ToList();
        var cluster = Clusters.FromLinks(predictions.Values.SelectMany(p => p.DuplicateOf.Select(d => (p.Id, d))));
        var missed = pairs.Where(p => cluster(p.Id) != cluster(p.Other)).Select(p => $"{p.Id} ↔ {p.Other}").ToList();
        var value = pairs.Count == 0 ? (double?)null : Math.Round((double)(pairs.Count - missed.Count) / pairs.Count, 4);
        var note = pairs.Count == 0 ? "no identifier pair in this split"
            : missed.Count == 0 ? $"{pairs.Count} of {pairs.Count} linked: " + string.Join(", ", pairs.Select(p => $"{p.Id} ↔ {p.Other}"))
            : "missed: " + string.Join(", ", missed);
        return new Metric("identifier_links_found", value, 1.0, realModels ? GateMode.Enforced : GateMode.Reported, note);
    }
}
