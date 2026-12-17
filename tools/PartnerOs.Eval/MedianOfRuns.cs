using System.Globalization;

namespace PartnerOs.Eval;

/// <summary>
/// ADR-0007 §4 (amended): a real-model gate is judged on the median of several runs, because run-to-run variance
/// can flip a borderline case. Each metric takes the median of its values; the note lists every run's value.
/// </summary>
internal static class MedianOfRuns
{
    public const int RealModelRuns = 3;

    public static IReadOnlyList<SplitReport> Combine(IReadOnlyList<IReadOnlyList<SplitReport>> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (runs.Count == 1)
        {
            return runs[0];
        }

        return runs[0].Select((split, s) => split with
        {
            Metrics = split.Metrics.Select((metric, m) => Combine(metric, runs.Select(r => r[s].Metrics[m]).ToList())).ToList(),
        }).ToList();
    }

    private static Metric Combine(Metric first, List<Metric> values)
    {
        var numbers = values.Where(v => v.Value is not null).Select(v => v.Value!.Value).Order().ToList();
        if (numbers.Count == 0)
        {
            return first;
        }

        var median = Median(numbers);
        var middle = values.Where(v => v.Value is not null).OrderBy(v => Math.Abs(v.Value!.Value - median)).First();
        var each = string.Join(", ", values.Select(v => v.Value is { } x ? x.ToString("0.000", CultureInfo.InvariantCulture) : "—"));
        return middle with { Value = median, Note = $"median of {values.Count} runs ({each}); {middle.Note}" };
    }

    internal static double Median(List<double> sorted) => sorted.Count % 2 == 1
        ? sorted[sorted.Count / 2]
        : (sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2;
}
