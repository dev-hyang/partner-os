namespace PartnerOs.Eval.Tests;

/// <summary>ADR-0007 §4 (amended): real-model gates are judged on the median of 3 runs, never one run.</summary>
public sealed class MedianOfRunsTests
{
    private static IReadOnlyList<SplitReport> Run(double f1) =>
        [new SplitReport("holdout", 33, [new Metric("dedupe_pairwise_f1", f1, 0.85, GateMode.Enforced, $"TP {f1}")])];

    [Fact]
    public void One_borderline_run_below_the_line_does_not_fail_the_median()
    {
        var combined = MedianOfRuns.Combine([Run(0.909), Run(0.833), Run(0.909)]);

        var metric = combined[0].Metrics[0];
        Assert.Equal(0.909, metric.Value);
        Assert.False(metric.FailsBuild);
        Assert.StartsWith("median of 3 runs (0.909, 0.833, 0.909); TP 0.909", metric.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_runs_below_the_line_fail_it()
    {
        Assert.True(MedianOfRuns.Combine([Run(0.833), Run(0.909), Run(0.8)])[0].Metrics[0].FailsBuild);
    }

    [Fact]
    public void A_single_run_is_returned_unchanged()
    {
        var single = Run(0.8);

        Assert.Same(single, MedianOfRuns.Combine([single]));
    }

    [Fact]
    public void An_even_count_averages_the_middle_two()
    {
        Assert.Equal(0.85, MedianOfRuns.Median([0.8, 0.84, 0.86, 0.9]), 6);
    }
}
