using System.Globalization;

namespace PartnerOs.Eval;

/// <summary>Command-line options of the eval runner (eval/README.md "Running the eval").</summary>
internal sealed record EvalOptions(
    string? Out, string? Baseline, double? DuplicateThreshold, string Classifier, string? Model, string? Effort)
{
    /// <summary>openai-compatible only (ADR-0016): base URL, and the local JSON file and field holding the key.</summary>
    public string? BaseUrl { get; init; }

    public string? KeyFile { get; init; }

    public string? KeyField { get; init; }

    public const string Usage =
        "Usage: PartnerOs.Eval s1 [--out <dir>] [--baseline <report.json>] [--duplicate-threshold <0..1>]\n" +
        "                         [--classifier fake|claude|openai-compatible] [--model <id>]\n" +
        "                         [--effort low|medium|high|xhigh|max]   (claude only)\n" +
        "                         [--base-url <https url>] [--key-file <json>] [--key-field <a.b.c>]   (openai-compatible)\n" +
        "  A real classifier calls the model once or twice per kept signal and costs money. claude needs\n" +
        "  `ant auth login` or ANTHROPIC_API_KEY; openai-compatible reads the key from --key-file/--key-field or\n" +
        "  PARTNEROS_LLM_API_KEY. CI always uses the fake classifier.";

    public static readonly string[] Classifiers = ["fake", "claude", "openai-compatible"];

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
        if (!Classifiers.Contains(classifier))
        {
            return (null, "--classifier must be one of " + string.Join(", ", Classifiers) + ".");
        }

        if (classifier == "openai-compatible" && (Option(args, "--base-url") is null || Option(args, "--model") is null))
        {
            return (null, "--classifier openai-compatible needs --base-url and --model.");
        }

        var effort = Option(args, "--effort");
        if (effort is not null && !Efforts.Contains(effort))
        {
            return (null, "--effort must be one of " + string.Join(", ", Efforts) + ".");
        }

        var options = new EvalOptions(Option(args, "--out"), Option(args, "--baseline"), threshold, classifier, Option(args, "--model"), effort)
        {
            BaseUrl = Option(args, "--base-url"),
            KeyFile = Option(args, "--key-file"),
            KeyField = Option(args, "--key-field"),
        };
        return (options, null);
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
