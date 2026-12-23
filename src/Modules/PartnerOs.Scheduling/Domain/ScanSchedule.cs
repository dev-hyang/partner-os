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
    /// When the schedule last became active as it is now: created, re-enabled, rescheduled or brought back. Fires from
    /// before it are neither missed nor caught up. <see cref="LastFiredAt"/> itself is history and is never cleared.
    /// </summary>
    public DateTimeOffset ActiveFrom { get; private set; }

    /// <summary>
    /// Set when a restore removed the schedule (ADR-0020). The row stays, hidden from every normal query, so its run
    /// history keeps its name and fire position, and a later restore can bring the same schedule back.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool Deleted => DeletedAt is not null;

    /// <summary>Fires after this instant are due.</summary>
    public DateTimeOffset FiresAfter => LastFiredAt > ActiveFrom ? LastFiredAt.Value : ActiveFrom;

    public void RecordFired(DateTimeOffset fireTime)
    {
        if (LastFiredAt is null || fireTime > LastFiredAt)
        {
            LastFiredAt = fireTime;
        }
    }

    public static ScanSchedule Create(Guid workspaceId, ScheduleSpec spec, string updatedBy, DateTimeOffset now, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var schedule = Create(workspaceId, spec.Name, spec.Cron, spec.TimeZone, spec.Sources, spec.LookBack, spec.CatchUpWindow, updatedBy, now);
        schedule.Enabled = spec.Enabled;
        schedule.Id = id ?? schedule.Id;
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

    /// <summary>Back to an earlier spec, undeleting if needed. An unchanged schedule is left alone.</summary>
    public void Restore(ScheduleSpec spec, string updatedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (!Deleted && Same(spec))
        {
            return;
        }

        var wasDeleted = Deleted;
        DeletedAt = null;
        Update(spec, updatedBy, now);
        ActiveFrom = wasDeleted ? now : ActiveFrom;
    }

    public void Delete(string updatedBy, DateTimeOffset now)
    {
        DeletedAt = now;
        Touch(updatedBy, now, rescheduled: false);
    }

    /// <summary>A unique placeholder until <see cref="Restore"/> sets the real name in the same transaction.</summary>
    public void ParkName() => Name = $"restoring {Id}";

    public ScheduleSpec Spec() => new(Name, Cron, TimeZone, Sources, LookBack, CatchUpWindow, Enabled);

    private bool Same(ScheduleSpec spec) =>
        spec.Name == Name && spec.Cron == Cron && spec.TimeZone == TimeZone && spec.LookBack == LookBack
        && spec.CatchUpWindow == CatchUpWindow && spec.Enabled == Enabled && Sources.ToHashSet(StringComparer.Ordinal).SetEquals(spec.Sources);

    private void Touch(string updatedBy, DateTimeOffset now, bool rescheduled)
    {
        UpdatedBy = updatedBy;
        UpdatedAt = now;
        Revision++;
        if (rescheduled)
        {
            ActiveFrom = now;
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
            ActiveFrom = now,
        };
    }
}
