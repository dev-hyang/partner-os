using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Restores typed tokens in stored model output (summaries, reasons, evidence) for the signed-in user (ADR-0018 §7,
/// ADR-0019 condition 3). Runs locally against the workspace's map. <c>[SECRET]</c> and <c>[CODE: …]</c> have no
/// mapping and are never restored; an unknown token stays as it is.
/// </summary>
internal sealed partial class Reidentifier
{
    private readonly Dictionary<string, string> values;

    public Reidentifier(IEnumerable<RedactionEntry> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        values = map.GroupBy(e => e.Token, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
    }

    /// <summary>"[PERSON_3]", or "[URL_2: INT-102]" whose key part the model may have kept.</summary>
    [GeneratedRegex(@"\[((?:PERSON|EMAIL|PHONE|CUSTOMER|HOST|ID|URL|PROJECT)_[0-9]{1,6})(?::[^\]\n]{0,40})?\]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Token();

    public string? Restore(string? text) =>
        string.IsNullOrEmpty(text) ? text : Token().Replace(text, m => values.TryGetValue(m.Groups[1].Value, out var value) ? value : m.Value);

    public static async Task<Reidentifier> ForWorkspaceAsync(IRedactionMapStore store, Guid workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        return new Reidentifier(await store.LoadAsync(workspaceId, cancellationToken).ConfigureAwait(false));
    }
}
