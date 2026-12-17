namespace PartnerOs.Triage.Domain;

internal enum RelationKind
{
    Duplicate,
    Related,
    Upstream,
    Downstream,
}

/// <summary>
/// Something a Candidate is linked to, with the reason (PRD S1 §7 <c>Relation</c>, US-3): another signal
/// (<c>signal:&lt;id&gt;</c>) or a catalog service (<c>service:&lt;id&gt;</c>).
/// </summary>
internal sealed class Relation
{
    public const int MaxRef = 120;
    public const int MaxEvidence = 300;

    private Relation()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid CandidateId { get; private set; }

    public string RelatedRef { get; private set; } = string.Empty;

    public RelationKind Kind { get; private set; }

    /// <summary>The matcher's similarity for a signal; null for a service.</summary>
    public double? Score { get; private set; }

    /// <summary>The matched reference or contract and the classifier's one-line reason; model output, shown as data.</summary>
    public string? Evidence { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static string SignalRef(Guid signalId) => $"signal:{signalId}";

    public static string ServiceRef(string service) => Clip($"service:{service}", MaxRef);

    public static Relation Create(
        Guid workspaceId, Guid candidateId, string relatedRef, RelationKind kind, double? score, string? evidence, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        WorkspaceId = workspaceId,
        CandidateId = candidateId,
        RelatedRef = Clip(relatedRef, MaxRef),
        Kind = kind,
        Score = score,
        Evidence = evidence is null ? null : Clip(evidence, MaxEvidence),
        CreatedAt = now,
    };

    /// <summary>Moves the relation to the Candidate a merge kept (ADR-0019, merge note).</summary>
    public void MoveTo(Guid candidateId) => CandidateId = candidateId;

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;
}
