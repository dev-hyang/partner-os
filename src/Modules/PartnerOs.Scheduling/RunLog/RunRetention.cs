using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PartnerOs.Access.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.RunLog;

/// <summary>What one retention pass removed in one workspace.</summary>
internal sealed record RetentionResult(Guid WorkspaceId, int Runs, int UnacknowledgedFailures);

/// <summary>What one transaction removed: counts and dates only, for the audit.</summary>
internal sealed record RetentionBatch(int Runs, int UnacknowledgedFailures, DateTimeOffset Oldest, DateTimeOffset Newest);

/// <summary>The two cutoffs of a pass: the normal window, and the later cap for failures nobody has acknowledged.</summary>
internal sealed record RetentionWindow(int Days, DateTimeOffset Cutoff, int CapDays, DateTimeOffset CapCutoff)
{
    /// <param name="workspaceDays">The General tab's days, or null; never longer than the instance's (ADR-0010 §2).</param>
    public static RetentionWindow From(SchedulingOptions options, int? workspaceDays, DateTimeOffset now)
    {
        var days = Math.Min(workspaceDays ?? options.RunRetentionDays, options.RunRetentionDays);
        return new(days, now.AddDays(-days),
        options.UnacknowledgedRunCapDays, now.AddDays(-options.UnacknowledgedRunCapDays));
    }
}

/// <summary>
/// Deletes run records older than the retention window (PRD S1 §5.4 "kept for 90 days, with the window configurable";
/// ADR-0009 follow-up). Their per-source rows and step events go with them through the foreign-key cascade.
/// Failed or partial runs nobody has acknowledged stay until the cap (365 days), so the queue banner (US-8) does not
/// disappear early; running runs stay regardless of age. Each batch is deleted in one transaction with an audit
/// request that says how many runs went and why, never what was in them.
/// </summary>
internal sealed class RunRetention(
    SchedulingDbContext db, IntegrationEventRegistry events, IClock clock, IOptions<SchedulingOptions> options, IWorkspaceSettings settings)
{
    /// <summary>Runs deleted per transaction, so one pass never holds a long lock on the run log.</summary>
    internal const int BatchSize = 500;

    private static readonly Expression<Func<ScanRun, bool>> Unacknowledged = r =>
        (r.Status == ScanRunStatus.Failed || r.Status == ScanRunStatus.Partial) && r.AcknowledgedAt == null;

    public async Task<IReadOnlyList<RetentionResult>> PurgeAsync(CancellationToken ct)
    {
        // Any workspace with a run old enough for the shortest window someone can choose; its own window decides below.
        var shortest = clock.UtcNow.AddDays(-SchedulingOptions.MinRetentionDays);
        var workspaces = await db.Runs.AsNoTracking().Where(r => r.StartedAt < shortest && r.Status != ScanRunStatus.Running)
            .Select(r => r.WorkspaceId).Distinct().ToListAsync(ct).ConfigureAwait(false);

        var results = new List<RetentionResult>(workspaces.Count);
        foreach (var workspace in workspaces)
        {
            var general = await settings.GeneralAsync(workspace, ct).ConfigureAwait(false);
            var window = RetentionWindow.From(options.Value, general?.RunRetentionDays, clock.UtcNow);
            results.Add(await PurgeWorkspaceAsync(workspace, window, ct).ConfigureAwait(false));
        }

        return results;
    }

    private async Task<RetentionResult> PurgeWorkspaceAsync(Guid workspace, RetentionWindow window, CancellationToken ct)
    {
        var total = new RetentionResult(workspace, 0, 0);
        RetentionBatch? removed;
        do
        {
            removed = await PurgeBatchAsync(workspace, window, ct).ConfigureAwait(false);
            total = total with
            {
                Runs = total.Runs + (removed?.Runs ?? 0),
                UnacknowledgedFailures = total.UnacknowledgedFailures + (removed?.UnacknowledgedFailures ?? 0),
            };
        }
        while (removed?.Runs == BatchSize);

        return total;
    }

    private async Task<RetentionBatch?> PurgeBatchAsync(Guid workspace, RetentionWindow window, CancellationToken ct)
    {
        var batch = await db.Runs.AsNoTracking().Where(Expired(window)).Where(r => r.WorkspaceId == workspace)
            .OrderBy(r => r.StartedAt).Take(BatchSize)
            .Select(r => new { r.Id, r.StartedAt }).ToListAsync(ct).ConfigureAwait(false);
        if (batch.Count == 0)
        {
            return null;
        }

        var ids = batch.Select(b => b.Id).ToList();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        // Two deletes, so the count is what the database removed unseen even if someone acknowledges a run meanwhile.
        var unseen = await db.Runs.Where(r => ids.Contains(r.Id)).Where(Unacknowledged).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        var rest = await db.Runs.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        var removed = new RetentionBatch(unseen + rest, unseen, batch[0].StartedAt, batch[^1].StartedAt);
        db.AddIntegrationEvent(events, SchedulingAudit.Retention(workspace, removed, window, clock.UtcNow));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        return removed;
    }

    /// <summary>Finished and older than the cutoff; a failure still waiting for acknowledgement only once past the cap.</summary>
    private static Expression<Func<ScanRun, bool>> Expired(RetentionWindow window) => r =>
        r.StartedAt < window.Cutoff
        && r.Status != ScanRunStatus.Running
        && (r.StartedAt < window.CapCutoff
            || r.AcknowledgedAt != null
            || (r.Status != ScanRunStatus.Failed && r.Status != ScanRunStatus.Partial));
}
