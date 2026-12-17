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
internal sealed partial class Candidate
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

    /// <summary>0 (none) to 4 (critical), kept with <see cref="Urgency"/> so the queue sorts in the database.</summary>
    public int UrgencyRank { get; private set; }

    public bool NeedsHuman { get; private set; }

    public DateTimeOffset? SnoozedUntil { get; private set; }

    /// <summary>Why a person dismissed it (ADR-0019 §3); required on dismiss, cleared on reopen.</summary>
    public string? DismissReason { get; private set; }

    /// <summary>The Candidate this one was merged into; set only in state Merged.</summary>
    public Guid? MergedInto { get; private set; }

    /// <summary>PostgreSQL <c>xmin</c>: changes on every update, so a stale action is refused with 409 (ADR-0019 §3).</summary>
    public uint Version { get; private set; }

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

    /// <summary>
    /// Takes in one member signal's outcome. The first classified signal sets the type; the highest urgency wins. The
    /// Candidate needs a human only while none of its signals is classified, and then has no urgency (US-2).
    /// </summary>
    /// <param name="type">Null when the signal went to needs_human.</param>
    public void Absorb(string? type, string? urgency, DateTimeOffset now)
    {
        if (type is not null)
        {
            PrimaryType ??= type;
            Urgency = Rank(urgency) > Rank(Urgency) ? urgency : Urgency;
            UrgencyRank = Rank(Urgency);
            NeedsHuman = false;
        }
        else if (PrimaryType is null)
        {
            NeedsHuman = true;
            Urgency = null;
            UrgencyRank = 0;
        }

        UpdatedAt = now;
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

    internal static int Rank(string? urgency) => urgency switch
    {
        "low" => 1,
        "normal" => 2,
        "high" => 3,
        "critical" => 4,
        _ => 0,
    };
}
