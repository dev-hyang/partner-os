using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// The pattern detectors of ADR-0018 §3. Each pattern finds a candidate; the checks in <see cref="IsPhone"/> and
/// <see cref="IsCard"/> drop look-alikes (dates, versions, order numbers that fail the Luhn check).
/// </summary>
internal static partial class PatternDetectors
{
    /// <summary>Credential formats, most specific first. A match becomes [SECRET] and is never restored.</summary>
    public static readonly (string Kind, Regex Pattern)[] Secrets =
    [
        ("private_key", PrivateKey()),
        ("connection_string", ConnectionString()),
        ("url_credentials", UrlCredentials()),
        ("jwt", Jwt()),
        ("bearer", Bearer()),
        ("api_key", PrefixedKey()),
        ("password_pair", SecretPair()),
    ];

    [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|$)")]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"(?i)\b(?:server|host|data source)=[^;\s]+;[^\n]*?(?:password|pwd)=[^;\s]+;?")]
    private static partial Regex ConnectionString();

    [GeneratedRegex(@"(?i)\b[a-z][a-z0-9+.-]*://[^\s:/@]+:[^\s@/]+@[^\s/]+")]
    private static partial Regex UrlCredentials();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?i)\bbearer\s+[A-Za-z0-9._~+/=-]{16,}")]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\b(?:sk|pk|rk)[-_](?:live|test|proj)?[-_]?[A-Za-z0-9]{16,}\b|\bgh[pousr]_[A-Za-z0-9]{20,}\b|\bxox[abprs]-[A-Za-z0-9-]{10,}\b|\bAKIA[0-9A-Z]{16}\b")]
    private static partial Regex PrefixedKey();

    [GeneratedRegex(@"(?i)\b(?:password|passwd|pwd|secret|client_secret|api[_-]?key|access[_-]?key|token)\s*[:=]\s*[""']?[^\s""',;]{6,}")]
    private static partial Regex SecretPair();

    [GeneratedRegex(@"\bhttps?://[^\s<>""'\]\)]+", RegexOptions.IgnoreCase)]
    public static partial Regex Url();

    /// <summary>An issue key (INT-112) or a merge request number inside a URL, kept next to the URL's token.</summary>
    [GeneratedRegex(@"\b([A-Z][A-Z0-9]{1,9}-[0-9]{1,7})\b|/merge_requests/([0-9]{1,7})|/pull/([0-9]{1,7})")]
    public static partial Regex UrlKey();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")]
    public static partial Regex Email();

    [GeneratedRegex(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b")]
    public static partial Regex IpAddress();

    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b")]
    public static partial Regex NationalId();

    [GeneratedRegex(@"\b(?:\d[ -]?){12,18}\d\b")]
    public static partial Regex CardLike();

    [GeneratedRegex(@"(?<![\w-])\+?\(?\d[\d\s().-]{7,}\d(?![\w-])")]
    public static partial Regex PhoneLike();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}")]
    private static partial Regex IsoDate();

    public static bool IsPhone(string value)
    {
        var digits = value.Count(char.IsAsciiDigit);
        if (digits is < 9 or > 15 || IsoDate().IsMatch(value) || value.Contains('\n', StringComparison.Ordinal))
        {
            return false;
        }

        // Versions and dotted numbers (1.2.3.4) are not phone numbers; a phone has a space, dash, bracket or plus.
        return value.IndexOfAny([' ', '-', '(', '+']) >= 0;
    }

    public static bool IsCard(string value)
    {
        var digits = value.Where(char.IsAsciiDigit).Select(c => c - '0').ToArray();
        if (digits.Length is < 13 or > 19)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i];
            sum += i % 2 == 1 ? (d * 2 > 9 ? (d * 2) - 9 : d * 2) : d;
        }

        return sum % 10 == 0;
    }
}
