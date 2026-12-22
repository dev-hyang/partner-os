using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.RunLog;

/// <summary>What one retention pass removed in one workspace.</summary>
internal sealed record RetentionResult(Guid WorkspaceId, int Runs, DateTimeOffset Cutoff);

/// <summary>
/// Deletes run records older than the retention window (PRD S1 §5.4 "kept for 90 days, with the window configurable";
/// ADR-0009 follow-up). Their per-source rows and step events go with them through the foreign-key cascade.
/// Kept regardless of age: runs still running, and failed or partial runs nobody has acknowledged, because the queue
/// banner (US-8) must not disappear without someone seeing it. Each batch is deleted in one transaction with an audit
/// request that says how many runs went and why, never what was in them.
/// </summary>
internal sealed class RunRetention(
    SchedulingDbContext db, IntegrationEventRegistry events, IClock clock, IOptions<SchedulingOptions> options)
{
    /// <summary>Runs deleted per transaction, so one pass never holds a long lock on the run log.</summary>
    internal const int BatchSize = 500;

    public async Task<IReadOnlyList<RetentionResult>> PurgeAsync(CancellationToken ct)
    {
        var days = options.Value.RunRetentionDays;
        var cutoff = clock.UtcNow - TimeSpan.FromDays(days);
        var workspaces = await db.Runs.AsNoTracking().Where(Expired(cutoff))
            .Select(r => r.WorkspaceId).Distinct().ToListAsync(ct).ConfigureAwait(false);

        var results = new List<RetentionResult>(workspaces.Count);
        foreach (var workspace in workspaces)
        {
            var removed = await PurgeWorkspaceAsync(workspace, cutoff, days, ct).ConfigureAwait(false);
            results.Add(new RetentionResult(workspace, removed, cutoff));
        }

        return results;
    }

    private async Task<int> PurgeWorkspaceAsync(Guid workspace, DateTimeOffset cutoff, int days, CancellationToken ct)
    {
        var total = 0;
        int removed;
        do
        {
            removed = await PurgeBatchAsync(workspace, cutoff, days, ct).ConfigureAwait(false);
            total += removed;
        }
        while (removed == BatchSize);

        return total;
    }

    private async Task<int> PurgeBatchAsync(Guid workspace, DateTimeOffset cutoff, int days, CancellationToken ct)
    {
        var batch = await db.Runs.AsNoTracking().Where(Expired(cutoff)).Where(r => r.WorkspaceId == workspace)
            .OrderBy(r => r.StartedAt).Take(BatchSize)
            .Select(r => new { r.Id, r.StartedAt }).ToListAsync(ct).ConfigureAwait(false);
        if (batch.Count == 0)
        {
            return 0;
        }

        var ids = batch.Select(b => b.Id).ToList();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var deleted = await db.Runs.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        db.AddIntegrationEvent(events, SchedulingAudit.Retention(
            workspace, deleted, batch[0].StartedAt, batch[^1].StartedAt, cutoff, days, clock.UtcNow));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        db.ChangeTracker.Clear();
        return deleted;
    }

    /// <summary>Older than the cutoff, finished, and not a failure still waiting for acknowledgement.</summary>
    private static Expression<Func<ScanRun, bool>> Expired(DateTimeOffset cutoff) => r =>
        r.StartedAt < cutoff
        && r.Status != ScanRunStatus.Running
        && !((r.Status == ScanRunStatus.Failed || r.Status == ScanRunStatus.Partial) && r.AcknowledgedAt == null);
}
