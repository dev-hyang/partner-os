using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// The run log's read side (PRD S1 §5.4, US-8), newest first. Everything shown was written by the RunEventWriter or
/// the executor: counts, cost, codes and redacted errors. Nothing here is model output, so there is nothing to
/// re-identify (ADR-0019 cond. 3), and no signal text exists to leak (ADR-0009 §6).
/// </summary>
internal sealed class RunReader(SchedulingDbContext db, RunCancellation cancellations)
{
    public const int PageSize = 50;

    public async Task<RunPage> ListAsync(Guid workspaceId, (DateTimeOffset At, Guid Id)? before, CancellationToken ct)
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
        var next = runs.Count > PageSize ? Cursor(page[^1]) : null;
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

    /// <summary>Failed or partial runs nobody acknowledged: the queue page's banner (US-8).</summary>
    public async Task<BannerView> BannerAsync(Guid workspaceId, CancellationToken ct)
    {
        var open = db.Runs.AsNoTracking().Where(r => r.WorkspaceId == workspaceId && r.AcknowledgedAt == null
            && (r.Status == ScanRunStatus.Failed || r.Status == ScanRunStatus.Partial));
        var count = await open.CountAsync(ct).ConfigureAwait(false);
        var latest = await open.OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return new BannerView(count, latest is null ? null : (await ItemsAsync(workspaceId, [latest], ct).ConfigureAwait(false))[0]);
    }

    public static string Snake<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    public static bool TryDecode(string? cursor, out (DateTimeOffset At, Guid Id)? before)
    {
        before = null;
        if (string.IsNullOrEmpty(cursor))
        {
            return true;
        }

        var parts = cursor.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParse(parts[1], out var id))
        {
            return false;
        }

        before = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    private static string Cursor(ScanRun run) => string.Create(CultureInfo.InvariantCulture, $"{run.StartedAt.UtcTicks}_{run.Id:N}");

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
