namespace PartnerOs.SharedKernel.Ai;

/// <summary>
/// US dollars per million tokens. Defaults are the first-party list prices as of 2026-12 for prompts up to 100K
/// tokens; the cache rates assume reads at 0.1× and 5-minute writes at 1.25× the input price. Check them against
/// the pricing page before quoting cost numbers.
/// </summary>
public sealed class ModelPrice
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
