namespace PartnerOs.Triage.Domain;

internal enum CandidateState
{
    Open,
    Accepted,
    Dismissed,
    Snoozed,
    Merged,
}

/// <summary>
/// One need, grouped from one or more signals (PRD S1 §5.2 step 6, §7). Signal ids are values from the
/// Intake module; there is no foreign key across module schemas (ADR-0002).
/// </summary>
internal sealed class Candidate
{
    private Candidate()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public CandidateState State { get; private set; }

    public List<Guid> SignalIds { get; private set; } = [];

    public string? PrimaryType { get; private set; }

    public string? Urgency { get; private set; }

    public bool NeedsHuman { get; private set; }

    public DateTimeOffset? SnoozedUntil { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Candidate Open(Guid workspaceId, IEnumerable<Guid> signalIds, DateTimeOffset now)
    {
        var ids = signalIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new ArgumentException("A candidate needs at least one signal.", nameof(signalIds));
        }

        return new Candidate
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            State = CandidateState.Open,
            SignalIds = ids,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>Adds a signal judged to be the same need; adding one twice changes nothing (idempotent).</summary>
    public void LinkSignal(Guid signalId, DateTimeOffset now)
    {
        if (SignalIds.Contains(signalId))
        {
            return;
        }

        SignalIds.Add(signalId);
        UpdatedAt = now;
    }
}
