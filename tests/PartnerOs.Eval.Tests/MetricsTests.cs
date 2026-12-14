namespace PartnerOs.Eval.Tests;

/// <summary>The eval runner's scoring (ADR-0007, eval/README.md "Scoring"), on small hand-made cases.</summary>
public sealed class MetricsTests
{
    private static readonly GoldLabel[] Gold =
    [
        new("email:a", IsRequest: true, DupGroup: "G1", Injection: false, Split: "dev"),
        new("chat:b", IsRequest: true, DupGroup: "G1", Injection: false, Split: "dev"),
        new("tracker:c", IsRequest: true, DupGroup: null, Injection: false, Split: "dev"),
        new("mr:d", IsRequest: false, DupGroup: null, Injection: false, Split: "holdout"),
    ];

    [Fact]
    public void A_dropped_request_fails_the_enforced_gate_and_names_the_scenario()
    {
        var predictions = Predict(P("email:a", false), P("chat:b", true), P("tracker:c", true), P("mr:d", false));

        var report = Metrics.Score("all", Gold, predictions);

        var gate = report.Metrics.Single(m => m.Name == "filter_keeps_every_request");
        Assert.True(gate.FailsBuild);
        Assert.Contains("email:a", gate.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Reported_metrics_below_their_line_do_not_fail_the_build()
    {
        var predictions = Predict(P("email:a", true), P("chat:b", true), P("tracker:c", true), P("mr:d", true));

        var report = Metrics.Score("all", Gold, predictions);

        var precision = report.Metrics.Single(m => m.Name == "request_precision");
        Assert.Equal((0.75, false, false), (precision.Value!.Value, precision.Passed!.Value, precision.FailsBuild));
        Assert.DoesNotContain(report.Metrics, m => m.FailsBuild);
    }

    [Fact]
    public void Dedupe_counts_pairwise_decisions_and_reports_F1()
    {
        var linked = Predict(P("email:a", true), P("chat:b", true, "email:a"), P("tracker:c", true), P("mr:d", false));
        var unlinked = Predict(P("email:a", true), P("chat:b", true), P("tracker:c", true), P("mr:d", false));

        var perfect = Metrics.Score("all", Gold, linked).Metrics.Single(m => m.Name == "dedupe_accuracy");
        var none = Metrics.Score("all", Gold, unlinked).Metrics.Single(m => m.Name == "dedupe_accuracy");

        Assert.Equal(1.0, perfect.Value);
        Assert.Contains("F1 1", perfect.Note, StringComparison.Ordinal);
        Assert.Equal(Math.Round(2.0 / 3, 4), none.Value);
        Assert.Contains("F1 0 ", none.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Splits_are_scored_separately()
    {
        var predictions = Predict(P("email:a", true), P("chat:b", true), P("tracker:c", true), P("mr:d", false));

        Assert.Equal(3, Metrics.Score("dev", Gold, predictions).Scenarios);
        Assert.Equal(1, Metrics.Score("holdout", Gold, predictions).Scenarios);
    }

    [Fact]
    public void Clusters_join_chains_of_links()
    {
        var find = Clusters.FromLinks([("b", "a"), ("c", "b"), ("x", "y")]);

        Assert.Equal(find("a"), find("c"));
        Assert.NotEqual(find("a"), find("x"));
        Assert.Equal("solo", find("solo"));
    }

    [Fact]
    public void The_diff_lists_flipped_decisions_and_links()
    {
        var before = Predict(P("email:a", true), P("chat:b", true)).Values.ToList();
        var after = Predict(P("email:a", false), P("chat:b", true, "email:a"), P("tracker:c", true)).Values.ToList();

        var flips = EvalReport.Diff(after, before);

        Assert.Equal(
            [
                new Flip("chat:b", "duplicateOf", "none", "email:a"),
                new Flip("email:a", "kept", "true", "false"),
                new Flip("tracker:c", "scenario", "absent", "present"),
            ],
            flips);
        Assert.Empty(EvalReport.Diff(after, baseline: null));
    }

    private static Dictionary<string, Prediction> Predict(params Prediction[] items) => items.ToDictionary(i => i.Id);

    private static Prediction P(string id, bool kept, string? duplicateOf = null) =>
        new(id, kept, kept ? null : "bot_author", duplicateOf is null ? [] : [duplicateOf]);
}
