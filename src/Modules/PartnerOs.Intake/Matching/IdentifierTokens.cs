using System.Text.RegularExpressions;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// Identifier-like tokens of a signal for the add-only lexical channel (ADR-0008 §2): error codes and constants
/// (<c>ERR_PARCEL_WEIGHT_UNIT</c>), dotted or slashed configuration keys and paths (<c>awf.poll.maxBatchSize</c>),
/// and tokens that mix letters and digits (<c>E40213</c>). Plain words never qualify, and neither do URLs, e-mail
/// addresses, host names or issue keys (those are §3 references). Extracted locally; nothing leaves the machine.
/// </summary>
internal static partial class IdentifierTokens
{
    /// <summary>A bound per signal, so a pasted log cannot flood the index.</summary>
    public const int MaxPerSignal = 20;

    private const int MinLength = 6;
    private const int MaxLength = 64;

    private static readonly HashSet<string> HostOrFileEndings = new(StringComparer.OrdinalIgnoreCase)
    {
        "com", "net", "org", "io", "local", "dev", "internal", "de", "cn", "co", "uk", "app", "example", "test",
    };

    [GeneratedRegex(@"\bhttps?://\S+|[\w.+-]+@[\w.-]+\.\w+|\b[A-Z][A-Z0-9]{1,9}-[0-9]{1,7}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex NotIdentifiers();

    /// <summary>Snake case with at least one underscore, any letter case: ERR_PARCEL_WEIGHT_UNIT, carrier_id.</summary>
    [GeneratedRegex(@"(?<![\w.\-/])[A-Za-z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+(?![\w\-/]|\.\w)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Snake();

    /// <summary>Three or more dotted segments: awf.poll.maxBatchSize.</summary>
    [GeneratedRegex(@"(?<![\w.\-/@])[A-Za-z_][\w-]*(?:\.[A-Za-z_][\w-]*){2,}(?![\w\-/]|\.\w)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Dotted();

    /// <summary>Three or more slashed segments: charts/order-api/values-prod.yaml.</summary>
    [GeneratedRegex(@"(?<![\w.\-/])[A-Za-z_][\w.-]*(?:/[\w.-]+){2,}(?![\w\-/])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Slashed();

    /// <summary>Letters and digits in one word, starting with a letter: E40213, ERR4012.</summary>
    [GeneratedRegex(@"(?<![\w.\-/])(?=[A-Za-z]*\d)[A-Za-z][A-Za-z0-9]{4,}(?![\w\-/]|\.\w)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Alphanumeric();

    /// <summary>Distinct tokens in their first spelling; compare them case-insensitively.</summary>
    public static IReadOnlyList<string> Extract(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var cleaned = NotIdentifiers().Replace(text, " ");
        return new[] { Snake(), Dotted(), Slashed(), Alphanumeric() }
            .SelectMany(pattern => pattern.Matches(cleaned).Select(m => m.Value.TrimEnd('.')))
            .Where(Qualifies)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxPerSignal)
            .ToList();
    }

    /// <summary>The stored, matched form.</summary>
    public static string Key(string token) => token.ToLowerInvariant();

    private static bool Qualifies(string token)
    {
        if (token.Length is < MinLength or > MaxLength)
        {
            return false;
        }

        // "api.contoso.com" is a host, not a key; a key has an upper-case letter or an underscore somewhere.
        var lastDot = token.LastIndexOf('.');
        return lastDot < 0 || token.Contains('/', StringComparison.Ordinal)
            || !HostOrFileEndings.Contains(token[(lastDot + 1)..])
            || token.Any(c => char.IsUpper(c) || c == '_');
    }
}
