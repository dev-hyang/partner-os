using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>Internal host names, and any host under an internal domain (ADR-0018 §3, by list).</summary>
internal sealed class HostMatcher
{
    private readonly Regex? pattern;

    public HostMatcher(IEnumerable<string> hosts, IEnumerable<string> domains)
    {
        var parts = hosts.Where(h => h.Trim().Length >= 3).Select(h => Regex.Escape(h.Trim()))
            .Concat(domains.Where(d => d.Trim().Length >= 3).Select(d => @"(?:[a-z0-9-]+\.)*" + Regex.Escape(d.Trim().TrimStart('.'))))
            .ToList();
        if (parts.Count > 0)
        {
            // A host is also found as a segment of a dotted, slashed or snake-case token ("relay-02.queue.depth",
            // "/srv/relay-02/", "relay-02_conf"); hyphens stay part of host names (ADR-0018 §3, amended).
            pattern = new Regex(@"(?<![\p{L}\p{N}-])(?:" + string.Join("|", parts) + @")(?![\p{L}\p{N}-])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }

    public string Replace(string text, Func<string, string> tokenFor) =>
        pattern is null ? text : pattern.Replace(text, m => tokenFor(m.Value));
}
