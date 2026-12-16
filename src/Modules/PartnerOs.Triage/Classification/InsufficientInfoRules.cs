using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Deterministic "too little to triage" rules (PRD S1 US-2, CR-008): a signal whose text is only a link, or too short
/// to say what is needed and names no issue or merge request. They run on every kept signal whatever the model
/// answered, because the model tends to call a short, unclear request noise; the cost is that short chatter
/// ("thanks!") is routed too. The text is untrusted; it is only measured, never followed.
/// </summary>
internal static partial class InsufficientInfoRules
{
    public const string LinkOnly = "insufficient_info:link_only";
    public const string TooShort = "insufficient_info:too_short";

    /// <returns>The reason, or null when there is enough to triage.</returns>
    public static string? Check(ClassificationRequest request, int minWords)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A tracker item always belongs to a ticket, whose summary is the context.
        if (request.Source == "tracker")
        {
            return null;
        }

        var text = request.Source == "email" ? $"{request.Title} {request.Body}" : request.Body;
        var hasLink = Link().IsMatch(text);
        var words = Words(Mention().Replace(Link().Replace(text, " "), " "));
        if (hasLink && words < 3)
        {
            return LinkOnly;
        }

        return words < minWords && !Reference().IsMatch(text) ? TooShort : null;
    }

    /// <summary>Latin-script words, plus one word per two CJK characters (they are not space-separated).</summary>
    internal static int Words(string text) =>
        Word().Count(text) + (Cjk().Count(text) / 2);

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"@[\w.\-]+")]
    private static partial Regex Mention();

    /// <summary>An issue key (INT-112) or a merge request (!482).</summary>
    [GeneratedRegex(@"\b[A-Z][A-Z0-9]{1,9}-[0-9]{1,7}\b|(?<![\w/])![0-9]{1,7}\b")]
    private static partial Regex Reference();

    [GeneratedRegex(@"[A-Za-z0-9]+(?:['’][A-Za-z]+)?")]
    private static partial Regex Word();

    [GeneratedRegex(@"[぀-ヿ㐀-䶿一-鿿가-힯]")]
    private static partial Regex Cjk();
}
