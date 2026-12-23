namespace PartnerOs.Scheduling;

/// <summary>Scheduler and run settings (section "Scheduling"). Instance-wide; the workspace settings narrow them.</summary>
internal sealed class SchedulingOptions
{
    public const string SectionName = "Scheduling";

    /// <summary>Runs the scheduler loop. Off in tests that host the app without a database.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How often due fires are computed (ADR-0009 §2: every 15 s).</summary>
    public TimeSpan TickInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Retries per source inside a run (ADR-0009 §7: at most 3).</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>First retry delay; later ones grow exponentially with jitter.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Runs executed at the same time; overlapping runs on one source are still skipped by the lock.</summary>
    public int MaxConcurrentRuns { get; set; } = 4;

    /// <summary>Queued manual and scheduled runs waiting for a slot.</summary>
    public int QueueCapacity { get; set; } = 100;

    /// <summary>Days a run record is kept (PRD S1 §5.4: 90, configurable). A workspace can keep them shorter in the General settings tab.</summary>
    public int RunRetentionDays { get; set; } = 90;

    /// <summary>
    /// Days a failed or partial run nobody has acknowledged is kept (PRD S1 §5.4: 365). It outlives
    /// <see cref="RunRetentionDays"/> so the queue banner stays, but not forever.
    /// </summary>
    public int UnacknowledgedRunCapDays { get; set; } = 365;

    /// <summary>How often the retention pass runs; the first pass runs at start-up.</summary>
    public TimeSpan RetentionInterval { get; set; } = TimeSpan.FromHours(24);

    internal const int MinRetentionDays = 7;

    /// <summary>Bounds for <see cref="RunRetentionDays"/>: at least a week, at most ten years.</summary>
    internal bool HasValidRetention => RunRetentionDays is >= MinRetentionDays and <= 3650 && RetentionInterval >= TimeSpan.FromMinutes(1);

    /// <summary>The cap never ends before the normal window, and has the same ten-year ceiling.</summary>
    internal bool HasValidUnacknowledgedCap => UnacknowledgedRunCapDays >= RunRetentionDays && UnacknowledgedRunCapDays <= 3650;
}
