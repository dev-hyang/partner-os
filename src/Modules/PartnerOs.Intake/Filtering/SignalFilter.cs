using PartnerOs.Intake.Contracts;

namespace PartnerOs.Intake.Filtering;

/// <summary>The filter step's outcome for one signal (PRD S1 §5.2 step 2, US-1).</summary>
/// <param name="Keep">False when a rule dropped the signal.</param>
/// <param name="Rule">The code of the rule that dropped it, recorded as the reason; null when kept.</param>
internal sealed record FilterResult(bool Keep, string? Rule)
{
    public static readonly FilterResult Kept = new(true, null);

    public string Decision => Keep ? FilterDecisions.Keep : FilterDecisions.Drop;
}

internal static class FilterDecisions
{
    public const string Keep = "keep";
    public const string Drop = "drop";
}

/// <summary>
/// Deterministic noise rules. They read structural fields only (headers, bot flags, author), never the body, so
/// injected text cannot make a signal skip or pass the filter (ADR-0006). The first matching rule wins.
/// </summary>
internal sealed class SignalFilter
{
    public const string BotAuthor = "bot_author";
    public const string AutoReply = "auto_reply";
    public const string BulkMail = "bulk_mail";
    public const string NoReplySender = "noreply_sender";
    public const string OwnMessage = "own_message";

    private static readonly string[] NoReplyMarkers = ["noreply", "no-reply", "donotreply", "do-not-reply"];

    private readonly HashSet<string> selfIdentities;

    public SignalFilter(IEnumerable<string> selfIdentities)
    {
        this.selfIdentities = new HashSet<string>(
            selfIdentities.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    public FilterResult Evaluate(NormalizedSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        var rule = FirstMatch(signal);
        return rule is null ? FilterResult.Kept : new FilterResult(false, rule);
    }

    private string? FirstMatch(NormalizedSignal signal)
    {
        if (IsOwnMessage(signal))
        {
            return OwnMessage;
        }

        if (Attribute(signal, "isBot") == "true")
        {
            return BotAuthor;
        }

        if (IsAutoReply(signal))
        {
            return AutoReply;
        }

        if (IsBulkMail(signal))
        {
            return BulkMail;
        }

        return IsNoReplySender(signal) ? NoReplySender : null;
    }

    private bool IsOwnMessage(NormalizedSignal signal)
    {
        var author = signal.Author.Trim();
        if (selfIdentities.Contains(author))
        {
            return true;
        }

        // An email author can be "Display Name <address>"; compare the address too.
        var open = author.LastIndexOf('<');
        var close = author.LastIndexOf('>');
        return open >= 0 && close > open && selfIdentities.Contains(author[(open + 1)..close]);
    }

    /// <summary>RFC 3834: any Auto-Submitted value other than "no" marks an automatic message.</summary>
    private static bool IsAutoReply(NormalizedSignal signal)
    {
        var autoSubmitted = Attribute(signal, "header.Auto-Submitted");
        if (autoSubmitted is not null && !autoSubmitted.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Attribute(signal, "header.X-Autoreply") is not null
            || Attribute(signal, "header.X-Autorespond") is not null;
    }

    private static bool IsBulkMail(NormalizedSignal signal)
    {
        if (Attribute(signal, "header.List-Unsubscribe") is not null || Attribute(signal, "header.List-Id") is not null)
        {
            return true;
        }

        var precedence = Attribute(signal, "header.Precedence");
        return precedence is not null
            && (precedence.Equals("bulk", StringComparison.OrdinalIgnoreCase)
                || precedence.Equals("list", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsNoReplySender(NormalizedSignal signal)
    {
        if (signal.Provenance.Source != "email")
        {
            return false;
        }

        var author = signal.Author;
        var at = author.IndexOf('@', StringComparison.Ordinal);
        var local = at > 0 ? author[..at] : author;
        return NoReplyMarkers.Any(m => local.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    private static string? Attribute(NormalizedSignal signal, string key) =>
        signal.Attributes.TryGetValue(key, out var value) ? value : null;
}
