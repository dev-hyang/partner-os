namespace PartnerOs.Scheduling.Cron;

/// <summary>What the scheduler does for one schedule at one tick.</summary>
/// <param name="Run">The fire to run now (on time or catch-up); null when nothing runs.</param>
/// <param name="IsCatchUp">True when <paramref name="Run"/> is a catch-up for a missed fire.</param>
/// <param name="Missed">Fires that passed while the app was not running; each is recorded as a missed run.</param>
/// <param name="MissedNotRecorded">Older missed fires beyond the recording cap.</param>
/// <param name="Handled">The newest fire handled; stored so the next tick starts after it.</param>
internal sealed record FirePlan(
    DateTimeOffset? Run, bool IsCatchUp, IReadOnlyList<DateTimeOffset> Missed, int MissedNotRecorded, DateTimeOffset? Handled)
{
    public static readonly FirePlan Nothing = new(null, false, [], 0, null);
}

/// <summary>
/// Decides on-time, missed and catch-up fires (ADR-0009 §2, PRD S1 US-7 and US-8). Pure: the clock and the
/// schedule state are inputs, so DST and downtime cases are unit-tested without waiting.
/// </summary>
internal static class FirePlanner
{
    /// <summary>A fire handled within this delay counts as on time (US-7: runs start within 60 s).</summary>
    public static readonly TimeSpan OnTimeGrace = TimeSpan.FromSeconds(60);

    /// <summary>At most this many missed fires are recorded one by one; older ones are counted.</summary>
    public const int MaxMissedRecorded = 20;

    /// <summary>Limits how far back a tick enumerates, so a long outage cannot make one tick slow.</summary>
    public static readonly TimeSpan MaxLookBehind = TimeSpan.FromDays(7);

    public static FirePlan Plan(CronSchedule schedule, DateTimeOffset firesAfter, TimeSpan catchUpWindow, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var after = firesAfter < now - MaxLookBehind ? now - MaxLookBehind : firesAfter;
        var due = schedule.Between(after, now).ToList();
        if (due.Count == 0)
        {
            return FirePlan.Nothing;
        }

        var latest = due[^1];
        var onTime = now - latest <= OnTimeGrace ? latest : (DateTimeOffset?)null;
        var missed = due.Where(f => f != onTime).ToList();

        // Exactly one catch-up run, for the newest missed fire, and only if nothing runs on time.
        DateTimeOffset? catchUp = null;
        if (onTime is null && missed.Count > 0 && now - missed[^1] <= catchUpWindow)
        {
            catchUp = missed[^1];
        }

        var recorded = missed.Count > MaxMissedRecorded ? missed[^MaxMissedRecorded..] : missed;
        return new FirePlan(onTime ?? catchUp, catchUp is not null, recorded, missed.Count - recorded.Count, latest);
    }
}
