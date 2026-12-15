namespace PartnerOs.Triage.Classification;

/// <summary>Configuration section "Triage:Classifier" (ADR-0015 §3). No credential is ever read from here.</summary>
internal sealed class ClassifierOptions
{
    public const string Section = "Triage:Classifier";

    /// <summary>"fake" (default; tests and CI), "claude" (ADR-0015) or "openai-compatible" (ADR-0016, Proposed).</summary>
    public string Provider { get; set; } = "fake";

    public string Model { get; set; } = "claude-haiku-5-5";

    /// <summary>Set explicitly (ADR-0015 §3): low | medium | high | xhigh | max.</summary>
    public string Effort { get; set; } = "low";

    /// <summary>openai-compatible only: the gateway's base URL, for example <c>https://gateway.example/v1</c>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// openai-compatible only: a local JSON file outside the repository that holds the key, read at run time
    /// (environment variables expand). The key itself is never put in configuration.
    /// </summary>
    public string? ApiKeyFile { get; set; }

    /// <summary>openai-compatible only: the dotted path of the key's field in <see cref="ApiKeyFile"/>.</summary>
    public string? ApiKeyField { get; set; }

    /// <summary>Includes the model's thinking tokens, so it is well above the size of the JSON answer.</summary>
    public int MaxOutputTokens { get; set; } = 4096;

    /// <summary>Price per million tokens by model id; a model without a price records a null cost.</summary>
    public Dictionary<string, ModelPrice> Prices { get; set; } = ModelPrice.Defaults();
}

/// <summary>
/// US dollars per million tokens. Defaults are the first-party list prices as of 2026-12 for prompts up to 100K
/// tokens; the cache rates assume reads at 0.1× and 5-minute writes at 1.25× the input price. Check them against
/// the pricing page before quoting cost numbers.
/// </summary>
internal sealed class ModelPrice
{
    public decimal Input { get; set; }

    public decimal Output { get; set; }

    public decimal CacheRead { get; set; }

    public decimal CacheWrite { get; set; }

    public static Dictionary<string, ModelPrice> Defaults() => new(StringComparer.Ordinal)
    {
        ["claude-haiku-5-5"] = new() { Input = 0.10m, Output = 0.50m, CacheRead = 0.01m, CacheWrite = 0.125m },
        ["claude-opus-5-5"] = new() { Input = 4m, Output = 20m, CacheRead = 0.20m, CacheWrite = 5m },
    };

    /// <param name="input">All input tokens, cached ones included.</param>
    public decimal Cost(long input, long output, long cacheRead, long cacheWrite)
    {
        var uncached = Math.Max(0, input - cacheRead - cacheWrite);
        var total = (uncached * Input) + (output * Output) + (cacheRead * CacheRead) + (cacheWrite * CacheWrite);
        return total / 1_000_000m;
    }
}
