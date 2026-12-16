using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PartnerOs.Eval;

/// <summary>A scenario whose prediction changed since the baseline report (ADR-0007 §5).</summary>
internal sealed record Flip(string Id, string Field, string Before, string After);

internal sealed record EvalReport(
    string Suite,
    DateTimeOffset RanAt,
    string EmbeddingModel,
    string ClassifierModel,
    IReadOnlyList<SplitReport> Splits,
    IReadOnlyList<Prediction> Predictions,
    IReadOnlyList<Flip> Flips)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public bool FailsBuild => Splits.Any(s => s.Metrics.Any(m => m.FailsBuild));

    /// <summary>Compares predictions with an earlier report's: request decision and duplicate links.</summary>
    public static IReadOnlyList<Flip> Diff(IReadOnlyList<Prediction> current, IReadOnlyList<Prediction>? baseline)
    {
        if (baseline is null)
        {
            return [];
        }

        var before = baseline.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var flips = new List<Flip>();
        foreach (var now in current.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            if (!before.TryGetValue(now.Id, out var then))
            {
                flips.Add(new Flip(now.Id, "scenario", "absent", "present"));
                continue;
            }

            if (then.Kept != now.Kept)
            {
                flips.Add(new Flip(now.Id, "kept", Text(then.Kept), Text(now.Kept)));
            }

            if (Label(then) != Label(now))
            {
                flips.Add(new Flip(now.Id, "class", Label(then), Label(now)));
            }

            var (a, b) = (Links(then), Links(now));
            if (a != b)
            {
                flips.Add(new Flip(now.Id, "duplicateOf", a, b));
            }
        }

        return flips;
    }

    public string ToMarkdown()
    {
        var md = new StringBuilder();
        md.AppendLine(CultureInfo.InvariantCulture, $"# Eval {Suite} — {RanAt:yyyy-MM-dd HH:mm} UTC");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture,
            $"Embedding: `{EmbeddingModel}`. Classifier: `{ClassifierModel}`. Result: **{(FailsBuild ? "FAIL" : "PASS")}** (enforced gates only).");
        md.AppendLine();
        md.AppendLine("| Metric | Pass line | Gate | " + string.Join(" | ", Splits.Select(s => $"{s.Split} (n={s.Scenarios})")) + " | Note |");
        md.AppendLine("|---|---|---|" + string.Concat(Splits.Select(_ => "---|")) + "---|");
        // A metric over the whole run (redaction_leaks) is only on "all"; the other splits show a dash.
        foreach (var metric in Splits[^1].Metrics)
        {
            var values = Splits.Select(s => s.Metrics.SingleOrDefault(m => m.Name == metric.Name) is { } m ? Cell(m) : "—");
            md.AppendLine(CultureInfo.InvariantCulture,
                $"| {metric.Name} | {Line(metric)} | {Mode(metric.Mode)} | {string.Join(" | ", values)} | {Splits[^1].Metrics.Single(m => m.Name == metric.Name).Note} |");
        }

        md.AppendLine();
        md.AppendLine(Flips.Count == 0
            ? "No flips against the baseline (or no baseline given)."
            : $"{Flips.Count} flip(s) against the baseline:");
        foreach (var flip in Flips)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"- `{flip.Id}` {flip.Field}: {flip.Before} → {flip.After}");
        }

        return md.ToString();
    }

    private static string Cell(Metric metric) => metric.Value switch
    {
        null => "—",
        { } v => string.Create(CultureInfo.InvariantCulture, $"{(metric.LowerIsBetter ? v.ToString("0.######", CultureInfo.InvariantCulture) : v.ToString("0.000", CultureInfo.InvariantCulture))}{Mark(metric)}"),
    };

    private static string Mark(Metric metric) => metric.Passed switch
    {
        null => "",
        true => " ✓",
        false => " ✗",
    };

    private static string Mode(GateMode mode) => mode switch
    {
        GateMode.Enforced => "enforced",
        GateMode.Reported => "reported",
        GateMode.Information => "info",
        _ => "pending",
    };

    private static string Line(Metric metric) => metric.Mode == GateMode.Information
        ? "—"
        : metric.PassLineText is { } text ? text
        : string.Create(CultureInfo.InvariantCulture, $"{(metric.LowerIsBetter ? "≤ " : "")}{metric.PassLine:0.00}");

    private static string Label(Prediction p) => p.NeedsHuman is { } reason
        ? $"needs_human({reason})"
        : p.Class is { } c ? $"{c.Type}/{c.Urgency}" : "none";

    private static string Text(bool value) => value ? "true" : "false";

    private static string Links(Prediction p) => p.DuplicateOf.Count == 0 ? "none" : string.Join(",", p.DuplicateOf.Order(StringComparer.Ordinal));
}
