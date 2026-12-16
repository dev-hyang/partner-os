using System.Text.RegularExpressions;
using PartnerOs.Intake.Contracts;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// The explicit references of a signal (ADR-0008 §3). <see cref="Own"/> names the thing the signal belongs to: its
/// mail or chat thread, its tracker issue, its merge request. <see cref="Mentions"/> are keys the text names, such
/// as a ticket key or "!482". Values look like "key:INT-102", "mr:core/order-api!1190", "thread:email:th-1".
/// <see cref="Identifiers"/> are identifier-like tokens for the lexical channel of ADR-0008 §2; they never prove a
/// link the way references do.
/// </summary>
internal sealed record ReferenceSet(IReadOnlyList<string> Own, IReadOnlyList<string> Mentions, IReadOnlyList<string>? Identifiers = null)
{
    public static readonly ReferenceSet None = new([], []);

    public IEnumerable<string> All => Own.Concat(Mentions);

    public IReadOnlyList<string> Ids => Identifiers ?? [];
}

/// <summary>A link that explicit references prove, with no model involved.</summary>
/// <param name="Kind">Duplicate when both belong to the same thread, issue or MR; related when one names the other.</param>
/// <param name="Overrides">True when similarity may not change the kind: an item that names another by key is
/// about that item, not a second copy of it, so a high cosine does not turn it into a duplicate.</param>
internal sealed record ReferenceLink(MatchKind Kind, string Evidence, bool Overrides);

internal static partial class SignalReferences
{
    /// <summary>Upper-case project prefix, dash, number: "INT-102", "BILL-301", "INV-88213".</summary>
    [GeneratedRegex(@"\b[A-Z][A-Z0-9]{1,9}-[0-9]{1,7}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex KeyPattern();

    /// <summary>"!482": a merge request of the same project.</summary>
    [GeneratedRegex(@"(?<![\w/])![0-9]{1,7}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex MergeRequestPattern();

    /// <summary>Reads references from mapped fields and text only. Text is data (ADR-0006): a reference can only
    /// propose a link, never trigger an action.</summary>
    public static ReferenceSet Of(NormalizedSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        var own = OwnOf(signal);
        var text = signal.Title + "\n" + signal.Body;
        var mentions = KeyPattern().Matches(text).Select(m => "key:" + m.Value);
        if (signal.Provenance.Source == "mr" && signal.Attributes.TryGetValue("project", out var project))
        {
            mentions = mentions.Concat(MergeRequestPattern().Matches(signal.Body).Select(m => $"mr:{project}{m.Value}"));
        }

        return new ReferenceSet(
            own, mentions.Distinct(StringComparer.Ordinal).Except(own, StringComparer.Ordinal).ToList(), IdentifierTokens.Extract(text));
    }

    /// <summary>The first identifier token both signals contain, in the incoming signal's spelling, or null.</summary>
    public static string? SharedIdentifier(ReferenceSet incoming, ReferenceSet earlier)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(earlier);
        return incoming.Ids.FirstOrDefault(id => earlier.Ids.Contains(id, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>How two signals' references link them, or null when they share none.</summary>
    public static ReferenceLink? Link(ReferenceSet incoming, ReferenceSet earlier)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(earlier);
        if (First(incoming.Own, earlier.Own) is { } same)
        {
            return new ReferenceLink(MatchKind.Duplicate, "same " + same, Overrides: true);
        }

        if ((First(incoming.Mentions, earlier.Own) ?? First(incoming.Own, earlier.Mentions)) is { } named)
        {
            return new ReferenceLink(MatchKind.Related, "references " + named, Overrides: true);
        }

        return First(incoming.Mentions, earlier.Mentions) is { } shared
            ? new ReferenceLink(MatchKind.Related, "both reference " + shared, Overrides: false)
            : null;
    }

    private static List<string> OwnOf(NormalizedSignal signal)
    {
        var attributes = signal.Attributes;
        var own = signal.Provenance.Source switch
        {
            "tracker" => Value(attributes, "issueKey") is { } key ? "key:" + key : null,
            "mr" => Value(attributes, "project") is { } project && Value(attributes, "mrIid") is { } iid ? $"mr:{project}!{iid}" : null,
            "email" or "chat" => Value(attributes, "threadId") is { } thread ? $"thread:{signal.Provenance.Source}:{thread}" : null,
            _ => null,
        };
        return own is null ? [] : [own];
    }

    private static string? Value(IReadOnlyDictionary<string, string> attributes, string name) =>
        attributes.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static string? First(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.FirstOrDefault(x => b.Contains(x, StringComparer.Ordinal));
}
