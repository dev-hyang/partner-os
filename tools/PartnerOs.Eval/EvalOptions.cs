using System.Globalization;

namespace PartnerOs.Eval;

/// <summary>Command-line options of the eval runner (eval/README.md "Running the eval").</summary>
internal sealed record EvalOptions(
    string? Out, string? Baseline, double? DuplicateThreshold, string Classifier, string? Model, string? Effort)
{
    public const string Usage =
        "Usage: PartnerOs.Eval s1 [--out <dir>] [--baseline <report.json>] [--duplicate-threshold <0..1>]\n" +
        "                         [--classifier fake|claude] [--model <id>] [--effort low|medium|high|xhigh|max]\n" +
        "  --classifier claude calls the Claude API once or twice per kept signal and costs money; it needs\n" +
        "  `ant auth login` or ANTHROPIC_API_KEY. CI always uses the fake classifier.";

    public static readonly string[] Efforts = ["low", "medium", "high", "xhigh", "max"];

    /// <returns>The options, or an error message for a usage error.</returns>
    public static (EvalOptions? Options, string? Error) Parse(string[] args)
    {
        if (args.Length == 0 || args[0] != "s1")
        {
            return (null, Usage);
        }

        double? threshold = null;
        if (Option(args, "--duplicate-threshold") is { } text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value is < 0 or > 1)
            {
                return (null, "--duplicate-threshold must be a number between 0 and 1.");
            }

            threshold = value;
        }

        var classifier = Option(args, "--classifier") ?? "fake";
        if (classifier is not ("fake" or "claude"))
        {
            return (null, "--classifier must be fake or claude.");
        }

        var effort = Option(args, "--effort");
        if (effort is not null && !Efforts.Contains(effort))
        {
            return (null, "--effort must be one of " + string.Join(", ", Efforts) + ".");
        }

        return (new EvalOptions(Option(args, "--out"), Option(args, "--baseline"), threshold, classifier, Option(args, "--model"), effort), null);
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
