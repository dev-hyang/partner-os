namespace PartnerOs.SharedKernel.Ai;

/// <summary>
/// Configuration section "Ai" (ADR-0016 §5): the endpoints, models and roles every model-using feature reads.
/// The committed defaults carry no gateway URL and no key; a local file outside the repository adds those.
/// </summary>
public sealed class ModelCatalogOptions
{
    public const string Section = "Ai";

    public Dictionary<string, AiEndpoint> Endpoints { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, AiModel> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Endpoint names this instance may send (redacted) content to. Required for every non-local endpoint in the work
    /// instance, and set only in that instance's own config, never in this repository (ADR-0016, ADR-0018 §1).
    /// </summary>
    public List<string> ApprovedEndpoints { get; set; } = [];

    /// <summary>Job name (for example <see cref="ModelRoles.Classifier"/>) to catalog model id.</summary>
    public Dictionary<string, string> Roles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Where a model is served. The key itself is never configuration: only where to read it.</summary>
public sealed class AiEndpoint
{
    /// <summary>"fake", "claude", "openai-compatible" or "onnx".</summary>
    public string Kind { get; set; } = "";

    /// <summary>openai-compatible only: for example <c>https://gateway.example/v1</c>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>A local JSON file outside the repository holding the key (environment variables expand).</summary>
    public string? ApiKeyFile { get; set; }

    /// <summary>The dotted path of the key's field in <see cref="ApiKeyFile"/>.</summary>
    public string? ApiKeyField { get; set; }

    /// <summary>onnx only: the folder holding one sub-folder per model (environment variables expand).</summary>
    public string? Folder { get; set; }
}

public sealed class AiModel
{
    public string Endpoint { get; set; } = "";

    /// <summary>Values from <see cref="ModelCapabilities"/>.</summary>
    public List<string> Capabilities { get; set; } = [];

    /// <summary>The name the endpoint knows the model by, when it differs from the catalog id.</summary>
    public string? ProviderModel { get; set; }

    /// <summary>"prompt" (default: the schema is also written into the prompt) or "native" (the endpoint honours it).</summary>
    public string StructuredOutput { get; set; } = "prompt";

    /// <summary>Embedding only: text put before every input, for example "query: " for the e5 family.</summary>
    public string? InputPrefix { get; set; }

    /// <summary>Claude only: low | medium | high | xhigh | max.</summary>
    public string? Effort { get; set; }

    /// <summary>openai-compatible only: sampling temperature; 0 makes repeated runs comparable. Current Claude
    /// models reject sampling parameters, so the Claude client never sends one.</summary>
    public double? Temperature { get; set; }

    /// <summary>Classifier only: the needs_human confidence threshold measured for this model with the eval (PRD US-2,
    /// CR-008). Re-measure it when the model or the prompt changes; null keeps the default.</summary>
    public double? NeedsHumanBelow { get; set; }

    /// <summary>Classifier only: the lowest confidence at which batch accept may take a Candidate classified by this model
    /// (ADR-0019 condition 4). Set from the eval like <see cref="NeedsHumanBelow"/>; null means batch accept takes none.</summary>
    public double? BatchAcceptFrom { get; set; }

    /// <summary>Classifier only: the second-opinion mode measured for this model (ADR-0015 §7, CR-009): off, resample
    /// or check. Re-measure it when the model or the prompt changes; null keeps the default (off).</summary>
    public string? SecondOpinion { get; set; }

    /// <summary>Null records a null cost, shown as "—".</summary>
    public ModelPrice? Price { get; set; }

    public bool Enabled { get; set; } = true;
}

public static class ModelCapabilities
{
    public const string Chat = "chat";
    public const string Vision = "vision";
    public const string SpeechToText = "speech-to-text";
    public const string TextToSpeech = "text-to-speech";
    public const string Embedding = "embedding";
}

public static class ModelRoles
{
    public const string Classifier = "classifier";
    public const string Embedding = "embedding";
}
