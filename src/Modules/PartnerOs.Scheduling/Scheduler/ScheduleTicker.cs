using Microsoft.EntityFrameworkCore;
using PartnerOs.Scheduling.Cron;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Scheduler;

/// <summary>
/// One scheduler tick (ADR-0009 §2): for each enabled schedule, record missed fires, queue at most one run (on time
/// or catch-up), and remember the newest fire handled. Missed records and the new position are saved before the run
/// is queued, so a crash right after cannot queue the same fire twice.
/// </summary>
internal sealed class ScheduleTicker(SchedulingDbContext db, ScanQueue queue, IClock clock)
{
    public async Task<int> TickAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var active = await ActiveAsync(cancellationToken).ConfigureAwait(false);
        var toQueue = new List<RunParameters>();
        foreach (var (schedule, state) in active)
        {
            if (!CronSchedule.TryParse(schedule.Cron, schedule.TimeZone, out var cron, out _))
            {
                // Saving refuses invalid expressions (US-7); a bad row from before that check is ignored, not fatal.
                continue;
            }

            var plan = FirePlanner.Plan(cron!, Later(schedule.FiresAfter, state?.ResumedAt), schedule.CatchUpWindow, now);
            if (plan.Handled is null)
            {
                continue;
            }

            foreach (var fire in plan.Missed)
            {
                db.Runs.Add(ScanRun.Missed(schedule.WorkspaceId, schedule.Id, schedule.Sources, fire, now, state?.Revision ?? 0));
            }

            schedule.RecordFired(plan.Handled.Value);
            if (plan.Run is { } fireTime)
            {
                toQueue.Add(new RunParameters(
                    schedule.WorkspaceId, ScanRun.ScheduleTrigger(schedule.Id), schedule.Sources, schedule.LookBack,
                    fireTime, Reason: plan.IsCatchUp ? "catch-up for a missed fire" : null, ScheduleRevision: state?.Revision ?? 0));
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return toQueue.Count(queue.TryEnqueue);
    }

    /// <summary>
    /// Enabled schedules of workspaces that are not paused, each with its workspace's state from the same query, so the
    /// revision a run records is the one its parameters came from (ADR-0020 condition 3).
    /// </summary>
    private async Task<List<(ScanSchedule Schedule, ScheduleState? State)>> ActiveAsync(CancellationToken ct)
    {
        var rows = await db.Schedules.Where(s => s.Enabled)
            .GroupJoin(db.ScheduleStates, s => s.WorkspaceId, t => t.WorkspaceId, (s, states) => new { Schedule = s, states })
            .SelectMany(x => x.states.DefaultIfEmpty(), (x, state) => new { x.Schedule, State = state })
            .Where(x => x.State == null || x.State.PausedAt == null)
            .ToListAsync(ct).ConfigureAwait(false);
        return rows.Select(r => (r.Schedule, r.State)).ToList();
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset? b) => b > a ? b.Value : a;
}
