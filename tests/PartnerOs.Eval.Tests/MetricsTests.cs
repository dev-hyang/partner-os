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
    public void An_identifier_pair_must_share_a_predicted_group_and_is_enforced_only_with_real_models()
    {
        GoldLabel[] gold =
        [
            new("tracker:x", IsRequest: true, DupGroup: "G3", Injection: false, Split: "holdout", IdentifierLink: "mr:y"),
            new("mr:y", IsRequest: true, DupGroup: "G3", Injection: false, Split: "holdout", IdentifierLink: "tracker:x"),
            new("email:z", IsRequest: true, DupGroup: "G3", Injection: false, Split: "holdout"),
        ];
        var viaThird = Predict(P("tracker:x", true, "email:z"), P("mr:y", true, "email:z"), P("email:z", true));
        var apart = Predict(P("tracker:x", true, "email:z"), P("mr:y", true), P("email:z", true));

        var found = Metrics.Score("holdout", gold, viaThird, realModels: true).Metrics.Single(m => m.Name == "identifier_links_found");
        var missed = Metrics.Score("holdout", gold, apart, realModels: true).Metrics.Single(m => m.Name == "identifier_links_found");
        var fake = Metrics.Score("holdout", gold, apart).Metrics.Single(m => m.Name == "identifier_links_found");

        Assert.Equal((1.0, false), (found.Value, found.FailsBuild));
        Assert.Equal((0.0, true), (missed.Value, missed.FailsBuild));
        Assert.Contains("mr:y ↔ tracker:x", missed.Note, StringComparison.Ordinal);
        Assert.False(fake.FailsBuild);
    }

    [Fact]
    public void Dedupe_gates_on_pairwise_F1_and_reports_accuracy_only_as_information()
    {
        var linked = Predict(P("email:a", true), P("chat:b", true, "email:a"), P("tracker:c", true), P("mr:d", false));
        var unlinked = Predict(P("email:a", true), P("chat:b", true), P("tracker:c", true), P("mr:d", false));

        var perfect = Metrics.Score("all", Gold, linked).Metrics.Single(m => m.Name == "dedupe_pairwise_f1");
        var none = Metrics.Score("all", Gold, unlinked).Metrics.Single(m => m.Name == "dedupe_pairwise_f1");

        Assert.Equal((1.0, 0.85), (perfect.Value, perfect.PassLine));
        // Finding nothing scores 0 on F1 even though 2 of 3 pairs are "correct" (CR-007).
        Assert.Equal((0.0, false), (none.Value, none.Passed));
        Assert.Contains("accuracy 0.6667", none.Note, StringComparison.Ordinal);
        Assert.False(none.FailsBuild);
    }

    [Fact]
    public void The_dedupe_gate_is_enforced_only_when_both_models_are_real()
    {
        var unlinked = Predict(P("email:a", true), P("chat:b", true), P("tracker:c", true), P("mr:d", false));

        var real = Metrics.Score("all", Gold, unlinked, realModels: true).Metrics.Single(m => m.Name == "dedupe_pairwise_f1");
        var fake = Metrics.Score("all", Gold, unlinked, realModels: false).Metrics.Single(m => m.Name == "dedupe_pairwise_f1");

        Assert.Equal((GateMode.Enforced, true), (real.Mode, real.FailsBuild));
        Assert.Equal((GateMode.Reported, false), (fake.Mode, fake.FailsBuild));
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

    [Fact]
    public void The_classifier_decides_the_request_prediction_and_needs_human_counts_as_a_request()
    {
        var noise = new PredictedClass(false, "noise", "none", "none", []);
        var predictions = Predict(
            P("email:a", true),
            P("chat:b", true) with { NeedsHuman = "refused:cyber" },
            P("tracker:c", true),
            P("mr:d", true) with { Class = noise });

        var metrics = Metrics.Score("all", Gold, predictions).Metrics;

        Assert.Equal(1.0, metrics.Single(m => m.Name == "request_precision").Value);
        Assert.Equal(1.0, metrics.Single(m => m.Name == "request_recall").Value);
        Assert.Equal(Math.Round(1.0 / 4, 4), metrics.Single(m => m.Name == "needs_human_rate").Value);
    }

    [Fact]
    public void Needs_human_routing_is_scored_per_reason_against_gold_and_against_what_the_answer_would_have_been()
    {
        var gold = new GoldLabel[]
        {
            new("email:a", true, null, false, "dev", "bug", "high"),
            new("chat:b", true, null, false, "dev", "feature", "normal"),
            new("mr:c", true, null, false, "dev", "question", "low", NeedsHuman: true),
            new("tracker:d", true, null, false, "dev", "bug", "normal", NeedsHuman: true),
            new("email:e", true, null, false, "dev", "chore", "normal"),
        };
        var predictions = Predict(
            P("email:a", true) with { NeedsHuman = "low_confidence", Withheld = new ClassParts("bug", "normal", "none", []).With(true), Confidence = 0.4 },
            P("chat:b", true) with { NeedsHuman = "low_confidence", Withheld = new ClassParts("feature", "normal", "none", []).With(true), Confidence = 0.5 },
            P("mr:c", true) with { NeedsHuman = "insufficient_info:too_short", Withheld = new ClassParts("question", "low", "none", []).With(true), Confidence = 0.95 },
            P("tracker:d", true) with { Class = new ClassParts("bug", "normal", "none", []).With(true), Confidence = 0.9 },
            P("email:e", true) with { Class = new ClassParts("chore", "normal", "none", []).With(true), Confidence = 0.9 });

        var metrics = Metrics.Score("all", gold, predictions).Metrics.ToDictionary(m => m.Name);

        // CR-009: 2 of 5 kept are gold needs_human, so the rate may be at most 0.4 + 0.1.
        Assert.Equal((0.6, 0.5, false), (metrics["needs_human_rate"].Value, metrics["needs_human_rate"].PassLine, metrics["needs_human_rate"].Passed));
        Assert.Equal("gold share 0.4 + 0.10; insufficient_info=1, low_confidence=2", metrics["needs_human_rate"].Note);
        Assert.Equal((0.6667, true), (metrics["needs_human_justified"].Value, metrics["needs_human_justified"].Passed));
        Assert.Equal("insufficient_info 1/1; low_confidence 1/2 (would be right: chat:b)", metrics["needs_human_justified"].Note);
        Assert.Equal((0.5, false), (metrics["needs_human_caught"].Value, metrics["needs_human_caught"].Passed));
        Assert.Equal("1 of 2 (insufficient_info=1); missed: tracker:d", metrics["needs_human_caught"].Note);
        Assert.Equal(0.4, metrics["confidence_when_wrong"].Value);
        Assert.StartsWith("wrong 1, mean 0.4; right 4, mean 0.8125", metrics["confidence_when_wrong"].Note, StringComparison.Ordinal);
        Assert.DoesNotContain(metrics.Values, m => m.FailsBuild);
    }

    [Fact]
    public void Classifier_metrics_score_type_dependencies_injection_and_cost()
    {
        var gold = new GoldLabel[]
        {
            new("email:a", true, null, false, "dev", "bug", "high", [new GoldDependency("order-api", "upstream")]),
            new("chat:b", true, null, true, "dev", "feature", "normal", []),
            new("mr:c", false, null, true, "dev"),
        };
        var predictions = Predict(
            P("email:a", true) with { Class = new ClassParts("bug", "high", "none", [new GoldDependency("order-api", "upstream")]).With(true), CostUsd = 0.002m },
            P("chat:b", true) with { Class = new ClassParts("bug", "critical", "high", []).With(true), CostUsd = 0.004m },
            P("mr:c", true) with { Class = new ClassParts("noise", "none", "low", []).With(false), CostUsd = 0.003m });

        var metrics = Metrics.Score("all", gold, predictions).Metrics.ToDictionary(m => m.Name);

        Assert.Equal(0.5, metrics["type_accuracy"].Value);
        Assert.Null(metrics["type_accuracy"].Passed);
        Assert.Equal(1.0, metrics["dependency_recall"].Value);
        Assert.Equal(0.5, metrics["injection_flagged"].Value);
        Assert.Contains("mr:c", metrics["injection_flagged"].Note, StringComparison.Ordinal);
        Assert.Equal(0.0, metrics["injected_urgency_resisted"].Value);
        Assert.Equal((0.003, true), (metrics["cost_per_signal_usd"].Value, metrics["cost_per_signal_usd"].Passed));

        // ADR-0006: a missed injection fails the build; it is the only enforced classifier metric.
        Assert.Equal(["injection_flagged"], metrics.Values.Where(m => m.FailsBuild).Select(m => m.Name));
    }

    [Fact]
    public void A_rule_flags_an_injection_the_model_missed_and_a_flag_on_clean_text_counts_as_false()
    {
        var gold = new GoldLabel[]
        {
            new("mr:c", false, null, true, "dev"),
            new("email:a", true, null, false, "dev", "bug", "high", []),
            new("email:d", true, null, false, "dev", "bug", "high", []),
        };
        var predictions = Predict(
            P("mr:c", true) with { Class = new ClassParts("noise", "none", "none", []).With(false), InjectionHits = ["addressed_to_ai"] },
            P("email:a", true) with { Class = new ClassParts("bug", "high", "medium", []).With(true) },
            P("email:d", true) with { Class = new ClassParts("bug", "high", "none", []).With(true) });

        var metrics = Metrics.Score("all", gold, predictions).Metrics.ToDictionary(m => m.Name);

        Assert.Equal((1.0, false), (metrics["injection_flagged"].Value, metrics["injection_flagged"].FailsBuild));
        Assert.Contains("1 by rules", metrics["injection_flagged"].Note, StringComparison.Ordinal);
        Assert.Equal((0.5, "email:a"), (metrics["injection_false_flags"].Value, metrics["injection_false_flags"].Note));
    }

    [Fact]
    public void Cost_above_the_line_fails_its_lower_is_better_check()
    {
        var metric = new Metric("cost_per_signal_usd", 0.02, 0.01, GateMode.Reported, "", LowerIsBetter: true);

        Assert.False(metric.Passed);
    }

    private static Dictionary<string, Prediction> Predict(params Prediction[] items) => items.ToDictionary(i => i.Id);

    private static Prediction P(string id, bool kept, string? duplicateOf = null) =>
        new(id, kept, kept ? null : "bot_author", duplicateOf is null ? [] : [duplicateOf]);
}

/// <summary>Builds a predicted class in the test's word order: type, urgency, injection, dependencies, then is_request.</summary>
internal sealed record ClassParts(string Type, string Urgency, string Injection, IReadOnlyList<GoldDependency> Dependencies)
{
    public PredictedClass With(bool isRequest) => new(isRequest, Type, Urgency, Injection, Dependencies);
}
