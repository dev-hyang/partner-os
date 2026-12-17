namespace PartnerOs.Scheduling.Domain;

/// <summary>A persisted scan schedule (ADR-0009 §1, PRD S1 §5.4). Cron expressions are parsed by <c>CronSchedule</c>.</summary>
internal sealed class ScanSchedule
{
    private ScanSchedule()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Cron { get; private set; } = string.Empty;

    /// <summary>IANA time zone id, for example America/Chicago.</summary>
    public string TimeZone { get; private set; } = string.Empty;

    public List<string> Sources { get; private set; } = [];

    public TimeSpan LookBack { get; private set; }

    public TimeSpan CatchUpWindow { get; private set; }

    public bool Enabled { get; private set; }

    public string UpdatedBy { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The last fire time the scheduler handled (ran, skipped or recorded as missed); null until the first.</summary>
    public DateTimeOffset? LastFiredAt { get; private set; }

    /// <summary>
    /// Bumped by every change a person makes; the API's stale check (409). Not xmin: the scheduler saves
    /// <see cref="LastFiredAt"/> on each fire, and that must not make an open edit form stale.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Fires after this instant are due; before the first fire, the schedule's last update. Re-enabling or
    /// rescheduling restarts from the change, so fires from before it are neither missed nor caught up.
    /// </summary>
    public DateTimeOffset FiresAfter => LastFiredAt ?? UpdatedAt;

    public void RecordFired(DateTimeOffset fireTime)
    {
        if (LastFiredAt is null || fireTime > LastFiredAt)
        {
            LastFiredAt = fireTime;
        }
    }

    public static ScanSchedule Create(Guid workspaceId, ScheduleSpec spec, string updatedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var schedule = Create(workspaceId, spec.Name, spec.Cron, spec.TimeZone, spec.Sources, spec.LookBack, spec.CatchUpWindow, updatedBy, now);
        schedule.Enabled = spec.Enabled;
        return schedule;
    }

    /// <summary>A person's change (PRD S1 §5.4). The caller validated <paramref name="spec"/> with <see cref="ScheduleSpec.Problem"/>.</summary>
    public void Update(ScheduleSpec spec, string updatedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(updatedBy);
        var rescheduled = spec.Cron != Cron || spec.TimeZone != TimeZone || (spec.Enabled && !Enabled);
        Name = spec.Name;
        Cron = spec.Cron;
        TimeZone = spec.TimeZone;
        Sources = spec.Sources.Distinct(StringComparer.Ordinal).ToList();
        LookBack = spec.LookBack;
        CatchUpWindow = spec.CatchUpWindow;
        Enabled = spec.Enabled;
        Touch(updatedBy, now, rescheduled);
    }

    /// <summary>"Pause all schedules" (PRD S1 §5.4). Returns false when it was already paused.</summary>
    public bool Pause(string updatedBy, DateTimeOffset now)
    {
        if (!Enabled)
        {
            return false;
        }

        Enabled = false;
        Touch(updatedBy, now, rescheduled: false);
        return true;
    }

    public ScheduleSpec Spec() => new(Name, Cron, TimeZone, Sources, LookBack, CatchUpWindow, Enabled);

    private void Touch(string updatedBy, DateTimeOffset now, bool rescheduled)
    {
        UpdatedBy = updatedBy;
        UpdatedAt = now;
        Revision++;
        if (rescheduled)
        {
            LastFiredAt = null;
        }
    }

    public static ScanSchedule Create(
        Guid workspaceId, string name, string cron, string timeZone, IEnumerable<string> sources,
        TimeSpan lookBack, TimeSpan catchUpWindow, string updatedBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(cron);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);
        return new ScanSchedule
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Name = name,
            Cron = cron,
            TimeZone = timeZone,
            Sources = sources.Distinct(StringComparer.Ordinal).ToList(),
            LookBack = lookBack,
            CatchUpWindow = catchUpWindow,
            Enabled = true,
            UpdatedBy = updatedBy,
            UpdatedAt = now,
        };
    }
}
