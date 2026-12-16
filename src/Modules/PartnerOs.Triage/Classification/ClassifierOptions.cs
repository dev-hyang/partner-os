using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// The classifier's run-time settings (ADR-0015 §3), usually built from the model catalog by
/// <see cref="ClassifierModel.Options"/> (ADR-0016 §5). No credential is ever read from here.
/// </summary>
internal sealed class ClassifierOptions
{
    public const string Section = "Triage:Classifier";

    /// <summary>"fake" (default; tests and CI), "claude" (ADR-0015) or "openai-compatible" (ADR-0016, Proposed).</summary>
    public string Provider { get; set; } = "fake";

    public string Model { get; set; } = "claude-haiku-5-5";

    /// <summary>Set explicitly (ADR-0015 §3): low | medium | high | xhigh | max.</summary>
    public string Effort { get; set; } = "low";

    /// <summary>The catalog endpoint's name, used in error messages.</summary>
    public string? EndpointName { get; set; }

    /// <summary>openai-compatible only: "prompt" (default) also writes the schema into the prompt; "native" does not.</summary>
    public string StructuredOutput { get; set; } = "prompt";

    /// <summary>openai-compatible only: the gateway's base URL, for example <c>https://gateway.example/v1</c>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// openai-compatible only: a local JSON file outside the repository that holds the key, read at run time
    /// (environment variables expand). The key itself is never put in configuration.
    /// </summary>
    public string? ApiKeyFile { get; set; }

    /// <summary>openai-compatible only: the dotted path of the key's field in <see cref="ApiKeyFile"/>.</summary>
    public string? ApiKeyField { get; set; }

    /// <summary>openai-compatible only: sampling temperature, when the catalog sets one.</summary>
    public double? Temperature { get; set; }

    /// <summary>
    /// A valid answer with a lower confidence goes to the queue as needs_human (PRD S1 US-2: 0.6). The Classification
    /// settings tab will set this per workspace (PRD §5.6).
    /// </summary>
    public double NeedsHumanBelow { get; set; } = 0.6;

    /// <summary>A request with fewer words and no issue or MR key needs a human (CR-008 "too short").</summary>
    public int InsufficientInfoMinWords { get; set; } = 8;

    /// <summary>
    /// ADR-0015 §7 (CR-009): "off" (default), "resample" or "check", set per model in the catalog. A second call
    /// for signals that <see cref="SecondOpinionSelector"/> picks; a disagreement routes them to a human. Its
    /// tokens and cost are counted with the signal.
    /// </summary>
    public string SecondOpinion { get; set; } = "off";

    /// <summary>Temperature of the "resample" second call; the first call keeps the model's own.</summary>
    public double SecondOpinionTemperature { get; set; } = 1.0;

    /// <summary>Includes the model's thinking tokens, so it is well above the size of the JSON answer.</summary>
    public int MaxOutputTokens { get; set; } = 4096;

    /// <summary>Price per million tokens by model id; a model without a price records a null cost.</summary>
    public Dictionary<string, ModelPrice> Prices { get; set; } = ModelPrice.Defaults();
}
