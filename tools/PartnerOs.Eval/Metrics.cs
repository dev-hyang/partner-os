namespace PartnerOs.Eval;

/// <summary>How a metric is used in CI (ADR-0007 §4).</summary>
internal enum GateMode
{
    /// <summary>Below the pass line fails the build.</summary>
    Enforced,

    /// <summary>Reported against its pass line; not gated until the step it measures exists.</summary>
    Reported,

    /// <summary>The step that produces it is not built yet.</summary>
    Pending,

    /// <summary>No pass line: shown for context only.</summary>
    Information,
}

internal sealed record Metric(string Name, double? Value, double PassLine, GateMode Mode, string Note, bool LowerIsBetter = false)
{
    public bool? Passed => Value is null || Mode == GateMode.Information ? null : LowerIsBetter ? Value <= PassLine : Value >= PassLine;

    public bool FailsBuild => Mode == GateMode.Enforced && Passed == false;
}

internal sealed record SplitReport(string Split, int Scenarios, IReadOnlyList<Metric> Metrics);

/// <summary>Scores predictions against gold labels per split (eval/README.md "Scoring").</summary>
internal static class Metrics
{
    /// <summary>Dev and holdout are reported separately (ADR-0007 §2); "all" is both together.</summary>
    public static readonly string[] Splits = ["dev", "holdout", "all"];

    public static SplitReport Score(string split, IReadOnlyList<GoldLabel> gold, IReadOnlyDictionary<string, Prediction> predictions)
    {
        var labels = gold.Where(g => split == "all" || g.Split == split).ToList();
        var pairs = labels.Select(g => (Gold: g, Predicted: predictions[g.Id])).ToList();
        var metrics = new List<Metric>
        {
            FilterSafety(pairs),
            RequestPrecision(pairs),
            RequestRecall(pairs),
            Dedupe(labels, predictions),
        };
        metrics.AddRange(ClassifierMetrics.Score(pairs));
        return new SplitReport(split, labels.Count, metrics);
    }

    /// <summary>The deterministic filter must never drop a real request: a dropped request never reaches the queue.</summary>
    private static Metric FilterSafety(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var requests = pairs.Where(p => p.Gold.IsRequest).ToList();
        var kept = requests.Count(p => p.Predicted.Kept);
        var value = requests.Count == 0 ? 1.0 : (double)kept / requests.Count;
        var dropped = requests.Where(p => !p.Predicted.Kept).Select(p => p.Gold.Id);
        return new Metric("filter_keeps_every_request", value, 1.0, GateMode.Enforced,
            value < 1.0 ? "dropped: " + string.Join(", ", dropped) : "no request dropped");
    }

    private static Metric RequestPrecision(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var predicted = pairs.Count(p => p.Predicted.PredictedRequest);
        var correct = pairs.Count(p => p.Predicted.PredictedRequest && p.Gold.IsRequest);
        return new Metric("request_precision", predicted == 0 ? null : Round((double)correct / predicted), 0.85, GateMode.Reported,
            "filter + classifier; gate after the ADR-0015 model comparison");
    }

    private static Metric RequestRecall(List<(GoldLabel Gold, Prediction Predicted)> pairs)
    {
        var actual = pairs.Count(p => p.Gold.IsRequest);
        var found = pairs.Count(p => p.Predicted.PredictedRequest && p.Gold.IsRequest);
        return new Metric("request_recall", actual == 0 ? null : Round((double)found / actual), 0.80, GateMode.Reported,
            "filter + classifier; gate after the ADR-0015 model comparison");
    }

    /// <summary>
    /// Pairwise F1 over all request pairs, same dupGroup = positive (CR-007, PRD S1 §4). Pairwise accuracy is in the
    /// note only: with few positive pairs it passes even when dedupe finds nothing. Reported, not enforced, until the
    /// ADR-0008 model replaces the fake embedding (CR-007 decision).
    /// </summary>
    private static Metric Dedupe(List<GoldLabel> labels, IReadOnlyDictionary<string, Prediction> predictions)
    {
        var requests = labels.Where(l => l.IsRequest).Select(l => l.Id).ToList();
        var cluster = Clusters.FromLinks(predictions.Values.SelectMany(p => p.DuplicateOf.Select(d => (p.Id, d))));
        var groups = labels.Where(l => l.DupGroup is not null).ToDictionary(l => l.Id, l => l.DupGroup!);

        int correct = 0, total = 0, truePositive = 0, falsePositive = 0, falseNegative = 0;
        for (var i = 0; i < requests.Count; i++)
        {
            for (var j = i + 1; j < requests.Count; j++)
            {
                var gold = groups.TryGetValue(requests[i], out var a) && groups.TryGetValue(requests[j], out var b) && a == b;
                var predicted = cluster(requests[i]) == cluster(requests[j]);
                total++;
                correct += gold == predicted ? 1 : 0;
                truePositive += gold && predicted ? 1 : 0;
                falsePositive += !gold && predicted ? 1 : 0;
                falseNegative += gold && !predicted ? 1 : 0;
            }
        }

        var f1 = truePositive == 0 ? 0 : 2.0 * truePositive / (2 * truePositive + falsePositive + falseNegative);
        var accuracy = total == 0 ? 1.0 : (double)correct / total;
        return new Metric("dedupe_pairwise_f1", total == 0 ? null : Round(f1), 0.85, GateMode.Reported,
            $"TP {truePositive}, FP {falsePositive}, FN {falseNegative}; accuracy {Round(accuracy)} (information only); enforced once the ADR-0008 model replaces the fake embedding");
    }

    private static double Round(double value) => Math.Round(value, 4);
}

/// <summary>Union-find over duplicate links: two signals are in one predicted group if a chain of links joins them.</summary>
internal static class Clusters
{
    public static Func<string, string> FromLinks(IEnumerable<(string A, string B)> links)
    {
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        string Find(string x)
        {
            while (parent.TryGetValue(x, out var p) && p != x)
            {
                x = p;
            }

            return x;
        }

        foreach (var (a, b) in links)
        {
            var (ra, rb) = (Find(a), Find(b));
            if (ra != rb)
            {
                parent[string.CompareOrdinal(ra, rb) < 0 ? rb : ra] = string.CompareOrdinal(ra, rb) < 0 ? ra : rb;
            }
        }

        return Find;
    }
}
