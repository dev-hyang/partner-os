using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Cron;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>The schedules page's read side (PRD S1 §5.4, US-7): each schedule with its next 3 fire times and last run.</summary>
internal sealed class ScheduleReader(SchedulingDbContext db, IClock clock, ISourceScanner scanner)
{
    public const int NextFireCount = 3;

    public async Task<SchedulesView> ListAsync(Guid workspaceId, CancellationToken ct)
    {
        var schedules = await db.Schedules.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId)
            .OrderBy(s => s.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var triggers = schedules.Select(s => ScanRun.ScheduleTrigger(s.Id)).ToList();
        var lastRuns = await db.Runs.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && triggers.Contains(r.Trigger))
            .GroupBy(r => r.Trigger)
            .Select(g => g.OrderByDescending(r => r.StartedAt).Select(r => new { r.Trigger, r.Id, r.Status, r.StartedAt }).First())
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var byTrigger = lastRuns.ToDictionary(r => r.Trigger, r => new RunBrief(r.Id, RunReader.Snake(r.Status), r.StartedAt), StringComparer.Ordinal);
        var state = await db.ScheduleStates.AsNoTracking().FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct).ConfigureAwait(false);
        var paused = state?.PausedAt is { } at ? new PausedView(at, state.PausedBy!) : null;
        var now = clock.UtcNow;
        var views = schedules
            .Select(s => View(s, now, paused is not null, byTrigger.GetValueOrDefault(ScanRun.ScheduleTrigger(s.Id))))
            .ToList();
        return new SchedulesView(views, scanner.Sources.Order(StringComparer.Ordinal).ToList(), paused);
    }

    /// <summary>The next fire times of an expression being edited, or why it is invalid (US-7).</summary>
    public (NextFiresView? Fires, string? Problem) Next(string? cron, string? timeZone)
    {
        if (!CronSchedule.TryParse(cron ?? string.Empty, timeZone ?? string.Empty, out var parsed, out var error))
        {
            return (null, error);
        }

        return (new NextFiresView(parsed!.Next(clock.UtcNow, NextFireCount)), null);
    }

    private static ScheduleView View(ScanSchedule s, DateTimeOffset now, bool allPaused, RunBrief? lastRun)
    {
        // A disabled or paused schedule fires never; a row saved before validation existed shows no fires rather than failing the page.
        var fires = s.Enabled && !allPaused && CronSchedule.TryParse(s.Cron, s.TimeZone, out var cron, out _)
            ? cron!.Next(now, NextFireCount)
            : [];
        return new ScheduleView(
            s.Id, s.Name, s.Cron, s.TimeZone, s.Sources, (int)s.LookBack.TotalMinutes, (int)s.CatchUpWindow.TotalMinutes, s.Enabled,
            fires, lastRun, s.UpdatedBy, s.UpdatedAt, s.Revision);
    }
}
