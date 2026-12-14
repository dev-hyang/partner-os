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

    /// <summary>Fires after this instant are due; before the first fire, the schedule's last update.</summary>
    public DateTimeOffset FiresAfter => LastFiredAt ?? UpdatedAt;

    public void RecordFired(DateTimeOffset fireTime)
    {
        if (LastFiredAt is null || fireTime > LastFiredAt)
        {
            LastFiredAt = fireTime;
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
