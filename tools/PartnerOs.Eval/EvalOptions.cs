using System.Globalization;

namespace PartnerOs.Eval;

/// <summary>Command-line options of the eval runner (eval/README.md "Running the eval").</summary>
internal sealed record EvalOptions(
    string Command, string? Out, string? Baseline, double? DuplicateThreshold, string? Model, string? Effort)
{
    /// <summary>A local catalog file (ADR-0016 §5) instead of the default <c>%USERPROFILE%\.partner-os\ai.json</c>.</summary>
    public string? Settings { get; init; }

    /// <summary>A catalog id for the embedding role (ADR-0008), for example multilingual-e5-small.</summary>
    public string? EmbeddingModel { get; init; }

    /// <summary>s1 only: false runs without the redaction layer, for the on/off comparison (ADR-0018 §9).</summary>
    public bool Redaction { get; init; } = true;

    /// <summary>s1 only: overrides the model's second-opinion mode (ADR-0015 §7): "off", "resample" or "check".
    /// Null keeps the catalog's setting.</summary>
    public string? SecondOpinion { get; init; }

    /// <summary>s1 only: how many times to run; null means 3 with real models (ADR-0007 §4, median) and 1 with fakes.</summary>
    public int? Runs { get; init; }

    /// <summary>models only: send one tiny request to each enabled chat model.</summary>
    public bool Probe { get; init; }

    public const string Usage =
        "Usage: PartnerOs.Eval s1 [--out <dir>] [--baseline <report.json>] [--duplicate-threshold <0..1>]\n" +
        "                         [--model <catalog id>] [--effort low|medium|high|xhigh|max] [--embedding-model <catalog id>]\n" +
        "                         [--settings <ai.json>] [--redaction on|off]\n" +
        "                         [--second-opinion off|resample|check]\n" +
        "                         [--runs <n>]  (default: 3 with real models, judged on the median; 1 with fakes)\n" +
        "       PartnerOs.Eval models [--probe] [--settings <ai.json>]\n" +
        "  Models come from the catalog (Ai section of src/PartnerOs.Host/appsettings.json, overridden by\n" +
        "  %USERPROFILE%\\.partner-os\\ai.json). Without --model the classifier role's model is used (fake by default).\n" +
        "  A real model is called once or twice per kept signal and costs money. CI always uses the fake classifier.";

    public static readonly string[] Efforts = ["low", "medium", "high", "xhigh", "max"];

    /// <returns>The options, or an error message for a usage error.</returns>
    public static (EvalOptions? Options, string? Error) Parse(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("s1" or "models"))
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

        var effort = Option(args, "--effort");
        if (effort is not null && !Efforts.Contains(effort))
        {
            return (null, "--effort must be one of " + string.Join(", ", Efforts) + ".");
        }

        var redaction = Option(args, "--redaction") ?? "on";
        if (redaction is not ("on" or "off"))
        {
            return (null, "--redaction must be on or off.");
        }

        var second = Option(args, "--second-opinion");
        if (second is not (null or "off" or "resample" or "check"))
        {
            return (null, "--second-opinion must be off, resample or check.");
        }

        int? runs = null;
        if (Option(args, "--runs") is { } runText)
        {
            if (!int.TryParse(runText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n is < 1 or > 9)
            {
                return (null, "--runs must be a whole number from 1 to 9.");
            }

            runs = n;
        }

        var options = new EvalOptions(args[0], Option(args, "--out"), Option(args, "--baseline"), threshold, Option(args, "--model"), effort)
        {
            Settings = Option(args, "--settings"),
            EmbeddingModel = Option(args, "--embedding-model"),
            Probe = args.Contains("--probe"),
            Redaction = redaction == "on",
            SecondOpinion = second,
            Runs = runs,
        };
        return (options, null);
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
