using System.Text.RegularExpressions;

namespace PartnerOs.Scheduling.RunLog;

/// <summary>
/// Cleans text before it reaches the run log (ADR-0009 §6, PRD S1 US-8). It keeps the first line, removes quoted
/// fragments (where libraries put the data they choked on, such as a message body), masks secret-like strings and
/// email addresses, and caps the length. The writer never passes source text here on purpose; this is the
/// second line of defence for exception messages.
/// </summary>
internal static partial class LogRedactor
{
    public const int MaxLength = 200;
    public const string Mask = "[redacted]";

    public static string Redact(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = FirstLine(text);
        result = QuotedText().Replace(result, "\"…\"");
        result = Jwt().Replace(result, Mask);
        result = BearerToken().Replace(result, "Bearer " + Mask);
        result = UrlCredentials().Replace(result, "://" + Mask + "@");
        result = KeyValueSecret().Replace(result, m => m.Groups["key"].Value + "=" + Mask);
        result = KnownTokenPrefix().Replace(result, Mask);
        result = LongOpaqueToken().Replace(result, Mask);
        result = Email().Replace(result, "[email]");
        result = result.Trim();
        return result.Length > MaxLength ? result[..MaxLength] + "…" : result;
    }

    private static string FirstLine(string text)
    {
        var end = text.AsSpan().IndexOfAny('\r', '\n');
        return end < 0 ? text : text[..end];
    }

    [GeneratedRegex("\"[^\"]*\"|'[^']{2,}'|“[^”]*”|`[^`]*`")]
    private static partial Regex QuotedText();

    [GeneratedRegex(@"eyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?i)\bbearer\s+[A-Za-z0-9\-._~+/]+=*")]
    private static partial Regex BearerToken();

    [GeneratedRegex(@"://[^/\s:@]+:[^/\s@]+@")]
    private static partial Regex UrlCredentials();

    [GeneratedRegex(@"(?i)(?<key>password|passwd|pwd|secret|token|api[_-]?key|access[_-]?key|private[_-]?key|client[_-]?secret|authorization|cookie|credential)s?\s*[:=]\s*[^\s;,&)\]}]+")]
    private static partial Regex KeyValueSecret();

    [GeneratedRegex(@"\b(?:sk|pk|rk|ghp|gho|ghs|glpat|xox[abpr]|AKIA)[A-Za-z0-9_\-]{8,}")]
    private static partial Regex KnownTokenPrefix();

    [GeneratedRegex(@"[A-Za-z0-9+/_\-]{32,}={0,2}")]
    private static partial Regex LongOpaqueToken();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();
}
