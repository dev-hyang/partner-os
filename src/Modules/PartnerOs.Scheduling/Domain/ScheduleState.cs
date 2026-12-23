namespace PartnerOs.Scheduling.Domain;

/// <summary>
/// One row per workspace for what belongs to its schedules as a whole (ADR-0020): the revision every committed change
/// raises by one, and "Pause all". Every change locks this row first, so revisions follow the commit order.
/// </summary>
internal sealed class ScheduleState
{
    private ScheduleState()
    {
    }

    public Guid WorkspaceId { get; private set; }

    /// <summary>0 = the schedules as they were before the first versioned change.</summary>
    public int Revision { get; private set; }

    /// <summary>Set while "Pause all" is on. Operational, not a setting: audited, never in a snapshot (condition 4).</summary>
    public DateTimeOffset? PausedAt { get; private set; }

    public string? PausedBy { get; private set; }

    /// <summary>Fires from before this instant are neither missed nor caught up: the pause was on purpose.</summary>
    public DateTimeOffset? ResumedAt { get; private set; }

    public bool Paused => PausedAt is not null;

    public void Advance() => Revision++;

    public bool Pause(string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (Paused)
        {
            return false;
        }

        (PausedAt, PausedBy) = (now, userId);
        return true;
    }

    public bool Resume(DateTimeOffset now)
    {
        if (!Paused)
        {
            return false;
        }

        (PausedAt, PausedBy, ResumedAt) = (null, null, now);
        return true;
    }
}
