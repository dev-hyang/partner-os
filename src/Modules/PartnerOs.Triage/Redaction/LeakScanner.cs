namespace PartnerOs.Triage.Redaction;

/// <summary>
/// The fail-closed second pass (ADR-0018 §5): the pattern detectors over the final outgoing payload. Anything found
/// means a value would leave the device, so the call is not made.
/// </summary>
internal static class LeakScanner
{
    /// <returns>The kinds found (never the values); empty when the payload is clean.</returns>
    public static IReadOnlyList<string> Find(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var found = new List<string>();
        found.AddRange(PatternDetectors.Secrets.Where(s => s.Pattern.IsMatch(payload)).Select(_ => RedactionKinds.Secret));
        Add(found, "url", PatternDetectors.Url().IsMatch(payload));
        Add(found, "email", PatternDetectors.Email().IsMatch(payload));
        Add(found, "host", PatternDetectors.IpAddress().IsMatch(payload));
        Add(found, "id", PatternDetectors.NationalId().IsMatch(payload)
            || PatternDetectors.CardLike().Matches(payload).Any(m => PatternDetectors.IsCard(m.Value)));
        Add(found, "phone", PatternDetectors.PhoneLike().Matches(payload).Any(m => PatternDetectors.IsPhone(m.Value)));
        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    private static void Add(List<string> found, string kind, bool present)
    {
        if (present)
        {
            found.Add(kind);
        }
    }
}
