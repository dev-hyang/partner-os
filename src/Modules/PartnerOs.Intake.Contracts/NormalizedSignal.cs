namespace PartnerOs.Intake.Contracts;

/// <summary>Where a signal came from (PRD S1 §5.2 step 1).</summary>
public sealed record SourceProvenance(
    string Source,
    string SourceId,
    string Version,
    Uri Url,
    DateTimeOffset FetchedAt,
    string Origin);

/// <summary>
/// A source item mapped to the common signal shape. Source text is always untrusted (ADR-0006 §1):
/// the flag is not settable, so no adapter can mark content as trusted.
/// </summary>
public sealed record NormalizedSignal(
    SourceProvenance Provenance,
    string Author,
    DateTimeOffset ReceivedAt,
    string Title,
    string Body,
    IReadOnlyDictionary<string, string> Attributes)
{
    public bool Untrusted { get; } = true;
}
