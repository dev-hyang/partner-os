using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Which signals get a second classify call (CR-009 trial of CR-008 option 4). Only what is known before
/// classification is used: the text's shape, never a label or the first answer. The cues aim at the kinds the model
/// answers confidently but wrongly: several requests in one, mixed languages or scripts, and hedged or
/// self-contradicting asks.
/// </summary>
internal static partial class SecondOpinionSelector
{
    /// <returns>The first cue that matched (for the trace and the eval), or null when the signal is not selected.</returns>
    public static string? Cue(ClassificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var text = request.Title + "\n" + request.Body;
        if (Enumerated().Count(text) >= 2)
        {
            return "enumerated";
        }

        if (text.Count(c => c == '?') >= 2)
        {
            return "questions";
        }

        if (MixedScript(text))
        {
            return "script_mix";
        }

        if (AskConnector().IsMatch(text))
        {
            return "several_asks";
        }

        return Hedge().IsMatch(text) ? "hedged" : null;
    }

    /// <summary>Latin letters and at least three letters of another script (CJK, Cyrillic, …).</summary>
    private static bool MixedScript(string text)
    {
        var latin = text.Count(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'));
        var other = text.Count(c => char.IsLetter(c) && c > 'ɏ');
        return latin >= 3 && other >= 3;
    }

    [GeneratedRegex(@"(?:^|\s|\()(?:\(?[1-9][).]|[a-c]\))\s", RegexOptions.CultureInvariant)]
    private static partial Regex Enumerated();

    [GeneratedRegex(@"(?i)\b(?:also|separately|another thing|second(?:ly)?|on top of that|plus)\b[^.?!]*\b(?:please|can|could|would|need|add|change|fix|set up|rename|merge|remove)\b", RegexOptions.CultureInvariant)]
    private static partial Regex AskConnector();

    [GeneratedRegex(@"(?i)\b(?:or maybe|not sure|actually no|no rush|maybe (?:it'?s|it is|change)|on our side)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Hedge();
}
