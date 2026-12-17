namespace PartnerOs.Eval.Tests;

/// <summary>ADR-0019 condition 4: the lowest threshold with precision ≥ 0.95 over at least 15 qualifying Candidates.</summary>
public sealed class BatchAcceptCurveTests
{
    [Fact]
    public void Picks_the_lowest_threshold_that_keeps_precision_and_count()
    {
        // 16 right at 0.95, one wrong at 0.9 (16/17 = 0.94), one right at 0.85 (17/18 = 0.944): only 0.95 qualifies.
        var (labels, predictions) = Build(Enumerable.Repeat((0.95, true), 16).Append((0.9, false)).Append((0.85, true)));

        var metric = BatchAcceptCurve.Score(labels, predictions);

        Assert.Equal(0.95, metric.Value);
        Assert.Contains("≥0.90: 16/17", metric.Note, StringComparison.Ordinal);
        Assert.Equal(GateMode.Information, metric.Mode);
    }

    [Fact]
    public void Too_few_candidates_or_excluded_ones_leave_it_unset()
    {
        var (labels, predictions) = Build(Enumerable.Repeat((0.95, true), 14));
        predictions["s0"] = predictions["s0"] with { Linked = ["s1"] };
        predictions["s1"] = predictions["s1"] with { Class = Class("none") with { Injection = "low" } };

        var metric = BatchAcceptCurve.Score(labels, predictions);

        Assert.Null(metric.Value);
        Assert.Contains("12/12", metric.Note, StringComparison.Ordinal);
    }

    private static (List<GoldLabel> Labels, Dictionary<string, Prediction> Predictions) Build(IEnumerable<(double Confidence, bool Right)> rows)
    {
        var list = rows.ToList();
        var labels = list.Select((_, i) => new GoldLabel($"s{i}", true, null, false, "dev", "bug", "normal", Service: "billing-service")).ToList();
        var predictions = list.Select((r, i) => new Prediction($"s{i}", true, null, [], Class(r.Right ? "billing-service" : "ledger"), Confidence: r.Confidence))
            .ToDictionary(p => p.Id);
        return (labels, predictions);
    }

    private static PredictedClass Class(string service) => new(true, "bug", "normal", "none", [], service);
}
