using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// The run log's read side (PRD S1 §5.4, US-8), newest first. Everything shown was written by the RunEventWriter or
/// the executor: counts, cost, codes and redacted errors. Nothing here is model output, so there is nothing to
/// re-identify (ADR-0019 cond. 3), and no signal text exists to leak (ADR-0009 §6).
/// </summary>
internal sealed class RunReader(
    SchedulingDbContext db, RunCancellation cancellations, IInboxStatus inbox, IWorkspaceSettings settings)
{
    public const int PageSize = 50;

    public async Task<RunPage> ListAsync(Guid workspaceId, TimeCursor? before, CancellationToken ct)
    {
        var query = db.Runs.AsNoTracking().Where(r => r.WorkspaceId == workspaceId);
        if (before is { } cursor)
        {
            query = query.Where(r => r.StartedAt < cursor.At || (r.StartedAt == cursor.At && r.Id.CompareTo(cursor.Id) < 0));
        }

        var runs = await query.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id)
            .Take(PageSize + 1).ToListAsync(ct).ConfigureAwait(false);
        var page = runs.Take(PageSize).ToList();
        var items = await ItemsAsync(workspaceId, page, ct).ConfigureAwait(false);
        var next = runs.Count > PageSize ? new TimeCursor(page[^1].StartedAt, page[^1].Id).Encode() : null;
        return new RunPage(items, next);
    }

    public async Task<RunDetail?> FindAsync(Guid workspaceId, Guid id, CancellationToken ct)
    {
        var run = await db.Runs.AsNoTracking().FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return null;
        }

        var sources = await db.RunSources.AsNoTracking().Where(s => s.RunId == id).OrderBy(s => s.Source).ToListAsync(ct).ConfigureAwait(false);
        var events = await db.RunEvents.AsNoTracking().Where(e => e.RunId == id).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync(ct).ConfigureAwait(false);
        var item = (await ItemsAsync(workspaceId, [run], ct).ConfigureAwait(false))[0];
        return new RunDetail(
            item,
            sources.Select(s => new RunSourceView(
                s.Source, Snake(s.Status), s.CursorBefore, s.CursorAfter, s.Fetched, s.Filtered, s.New, s.Duplicates, s.NeedsHuman,
                s.Retries, s.Error)).ToList(),
            events.Select(e => new RunEventView(e.At, Snake(e.Level), Snake(e.Step), e.Source, e.Message, e.TraceId)).ToList(),
            run.CanRetry,
            run.Status == ScanRunStatus.Running && cancellations.IsRunning(run.Id),
            run.ScheduleRevision);
    }

    /// <summary>The queue page's banner: failed or partial runs nobody acknowledged (US-8), and exports that stopped (ADR-0022).</summary>
    public async Task<BannerView> BannerAsync(Guid workspaceId, CancellationToken ct)
    {
        var open = db.Runs.AsNoTracking().Where(r => r.WorkspaceId == workspaceId && r.AcknowledgedAt == null
            && (r.Status == ScanRunStatus.Failed || r.Status == ScanRunStatus.Partial));
        var count = await open.CountAsync(ct).ConfigureAwait(false);
        var latest = await open.OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return new BannerView(count, latest is null ? null : (await ItemsAsync(workspaceId, [latest], ct).ConfigureAwait(false))[0],
            await MissedExportsAsync(workspaceId, ct).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<MissedExport>> MissedExportsAsync(Guid workspaceId, CancellationToken ct)
    {
        var missed = inbox.MissedExports();
        if (missed.Count == 0)
        {
            return missed;
        }

        var off = await settings.TurnedOffSourcesAsync(workspaceId, ct).ConfigureAwait(false);
        return missed.Where(m => !off.Contains(m.Source)).ToList();
    }

    public static string Snake<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private async Task<List<RunItem>> ItemsAsync(Guid workspaceId, List<ScanRun> runs, CancellationToken ct)
    {
        var ids = runs.Select(r => r.Id).ToList();
        var errors = await db.RunEvents.AsNoTracking()
            .Where(e => ids.Contains(e.RunId) && e.Level == RunEventLevel.Error)
            .GroupBy(e => e.RunId).Select(g => new { RunId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.RunId, g => g.Count, ct).ConfigureAwait(false);
        var scheduleIds = runs.Select(r => ScheduleId(r.Trigger)).OfType<Guid>().Distinct().ToList();
        // Deleted schedules too: a run keeps the name of the schedule that started it.
        var names = await db.Schedules.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && scheduleIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct).ConfigureAwait(false);
        return runs.Select(r => new RunItem(
            r.Id, r.Trigger, ScheduleId(r.Trigger) is { } sid ? names.GetValueOrDefault(sid) : null, Snake(r.Status), r.Reason,
            r.StartedAt, r.EndedAt, r.Sources, r.Tokens, r.CostUsd, errors.GetValueOrDefault(r.Id), r.NeedsAcknowledgement,
            r.AcknowledgedAt, r.RetryOf, r.ScheduledFor)).ToList();
    }

    private static Guid? ScheduleId(string trigger) =>
        trigger.StartsWith("schedule:", StringComparison.Ordinal) && Guid.TryParse(trigger["schedule:".Length..], out var id) ? id : null;
}
