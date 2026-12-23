namespace PartnerOs.Scheduling.Domain;

internal enum ScanRunStatus
{
    Running,
    Succeeded,
    Partial,
    Failed,
    Skipped,
    Cancelled,
    Missed,
}

/// <summary>One scan, scheduled or manual (PRD S1 §5.4 run log, ADR-0009 §5).</summary>
internal sealed class ScanRun
{
    public const string UserTrigger = "user";

    private ScanRun()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    /// <summary>"schedule:&lt;id&gt;" or "user".</summary>
    public string Trigger { get; private set; } = string.Empty;

    public ScanRunStatus Status { get; private set; }

    /// <summary>Why a run was skipped or missed, for example "already running".</summary>
    public string? Reason { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public List<string> Sources { get; private set; } = [];

    public decimal CostUsd { get; private set; }

    public int Tokens { get; private set; }

    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public Guid? RetryOf { get; private set; }

    /// <summary>The look-back the run was started with, so a retry can use the same parameters (PRD S1 §5.4).</summary>
    public TimeSpan? LookBack { get; private set; }

    /// <summary>The fire time a scheduled, catch-up or missed run belongs to; null for manual runs.</summary>
    public DateTimeOffset? ScheduledFor { get; private set; }

    /// <summary>
    /// The schedule revision in force when the run started; the matching settings version is found through it (ADR-0020
    /// condition 3). Null for runs from before revisions existed.
    /// </summary>
    public int? ScheduleRevision { get; private set; }

    /// <summary>Never set: replaced by <see cref="ScheduleRevision"/>. The column stays until its removal is approved.</summary>
    public Guid? SettingsVersionId { get; private set; }

    public static string ScheduleTrigger(Guid scheduleId) => $"schedule:{scheduleId}";

    public static ScanRun Start(Guid workspaceId, string trigger, IEnumerable<string> sources, DateTimeOffset now) =>
        Create(workspaceId, trigger, sources, now, ScanRunStatus.Running, reason: null);

    public static ScanRun Start(RunParameters parameters, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var run = Create(parameters.WorkspaceId, parameters.Trigger, parameters.Sources, now, ScanRunStatus.Running, parameters.Reason);
        run.Apply(parameters);
        return run;
    }

    public static ScanRun Skip(RunParameters parameters, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var run = Skip(parameters.WorkspaceId, parameters.Trigger, parameters.Sources, reason, now);
        run.Apply(parameters);
        return run;
    }

    /// <summary>A fire time that passed while the app was down (PRD S1 US-8). It never ran.</summary>
    public static ScanRun Missed(
        Guid workspaceId, Guid scheduleId, IEnumerable<string> sources, DateTimeOffset fireTime, DateTimeOffset now, int? scheduleRevision = null)
    {
        var run = Create(workspaceId, ScheduleTrigger(scheduleId), sources, now, ScanRunStatus.Missed, "app was not running at the fire time");
        run.ScheduledFor = fireTime;
        run.ScheduleRevision = scheduleRevision;
        run.EndedAt = now;
        return run;
    }

    /// <summary>An overlapping trigger is recorded, never queued silently (PRD S1 US-7).</summary>
    public static ScanRun Skip(Guid workspaceId, string trigger, IEnumerable<string> sources, string reason, DateTimeOffset now)
    {
        var run = Create(workspaceId, trigger, sources, now, ScanRunStatus.Skipped, reason);
        run.EndedAt = now;
        return run;
    }

    /// <summary>Adds the classify calls of one source to the run's totals (PRD §5.4).</summary>
    public void AddUsage(long tokens, decimal costUsd)
    {
        Tokens = (int)Math.Min((long)Tokens + tokens, int.MaxValue);
        CostUsd += costUsd;
    }

    /// <summary>Failed, partial and cancelled runs can be retried with the same parameters (PRD S1 §5.4).</summary>
    public bool CanRetry => Status is ScanRunStatus.Failed or ScanRunStatus.Partial or ScanRunStatus.Cancelled;

    /// <summary>Failed and partial runs raise the queue banner until someone acknowledges them (PRD S1 US-8).</summary>
    public bool NeedsAcknowledgement => Status is ScanRunStatus.Failed or ScanRunStatus.Partial && AcknowledgedAt is null;

    /// <summary>Clears the banner. Returns false when there was nothing to acknowledge.</summary>
    public bool Acknowledge(DateTimeOffset now)
    {
        if (!NeedsAcknowledgement)
        {
            return false;
        }

        AcknowledgedAt = now;
        return true;
    }

    /// <summary>The same sources and look-back, linked to this run (PRD S1 §5.4 "retry a failed run").</summary>
    public RunParameters RetryParameters() => new(WorkspaceId, UserTrigger, Sources, LookBack, RetryOf: Id);

    public void Finish(ScanRunStatus status, DateTimeOffset now)
    {
        if (Status != ScanRunStatus.Running)
        {
            throw new InvalidOperationException($"Run {Id} is {Status}, not running.");
        }

        if (status is ScanRunStatus.Running or ScanRunStatus.Skipped or ScanRunStatus.Missed)
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Not a final status for a started run.");
        }

        Status = status;
        EndedAt = now;
    }

    private void Apply(RunParameters parameters)
    {
        LookBack = parameters.LookBack;
        ScheduledFor = parameters.ScheduledFor;
        RetryOf = parameters.RetryOf;
        ScheduleRevision = parameters.ScheduleRevision;
    }

    private static ScanRun Create(
        Guid workspaceId, string trigger, IEnumerable<string> sources, DateTimeOffset now, ScanRunStatus status, string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trigger);
        return new ScanRun
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Trigger = trigger,
            Status = status,
            Reason = reason,
            StartedAt = now,
            Sources = sources.Distinct(StringComparer.Ordinal).ToList(),
        };
    }
}

/// <summary>What a run is asked to do; shared by scheduled, catch-up, manual and retry runs (ADR-0009 §4).</summary>
/// <param name="ScheduleRevision">Set by the scheduler, which reads it with the schedule; otherwise read when the run starts.</param>
/// <param name="Reason">Optional note on the run, for example "catch-up".</param>
internal sealed record RunParameters(
    Guid WorkspaceId,
    string Trigger,
    IReadOnlyList<string> Sources,
    TimeSpan? LookBack = null,
    DateTimeOffset? ScheduledFor = null,
    Guid? RetryOf = null,
    string? Reason = null,
    int? ScheduleRevision = null);
