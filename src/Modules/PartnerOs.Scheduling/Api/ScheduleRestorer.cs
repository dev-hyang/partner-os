using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Replaces the whole set of schedules with an earlier snapshot (ADR-0020 condition 2): checked against the revision
/// the person saw, validated as a whole, applied in one transaction. Fire positions, the run log and "Pause all" stay.
/// </summary>
internal sealed class ScheduleRestorer(
    SchedulingDbContext db, ScheduleLedger ledger, IntegrationEventRegistry events, IClock clock, ISourceScanner scanner) : IScheduleSettings
{
    public async Task<ScheduleRestoreResult> RestoreAsync(ScheduleRestore restore, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(restore);
        if (ScheduleSnapshot.Parse(restore.Snapshot) is not { } wanted)
        {
            return new ScheduleRestoreResult(ScheduleRestoreStatus.Invalid, Problem: "This version cannot be read.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var state = await ledger.LockAsync(restore.WorkspaceId, cancellationToken).ConfigureAwait(false);
        if (state.Revision != restore.BaseRevision)
        {
            return new ScheduleRestoreResult(ScheduleRestoreStatus.Stale, state.Revision);
        }

        if (wanted.Problem(scanner.Sources.ToList()) is { } problem)
        {
            return new ScheduleRestoreResult(ScheduleRestoreStatus.Invalid, Problem: problem);
        }

        var caller = new Caller(restore.WorkspaceId, restore.UserId, restore.TraceId);
        var now = clock.UtcNow;
        var before = await ApplyAsync(caller, wanted, now, cancellationToken).ConfigureAwait(false);
        db.AddIntegrationEvent(events, SchedulingAudit.Restore(caller, restore.Version, before, wanted, now));
        await ledger.RecordAsync(state, caller, now, restore.Version, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new ScheduleRestoreResult(ScheduleRestoreStatus.Restored, state.Revision);
    }

    /// <summary>Returns the set as it was before.</summary>
    private async Task<ScheduleSnapshot> ApplyAsync(Caller caller, ScheduleSnapshot wanted, DateTimeOffset now, CancellationToken ct)
    {
        // Deleted schedules too: one the snapshot brings back keeps its id, its fire position and its run history.
        var all = await db.Schedules.IgnoreQueryFilters().Where(s => s.WorkspaceId == caller.WorkspaceId)
            .ToDictionaryAsync(s => s.Id, ct).ConfigureAwait(false);
        var before = ScheduleSnapshot.Of(all.Values.Where(s => !s.Deleted));
        await FreeNamesAsync(all, wanted, caller, now, ct).ConfigureAwait(false);

        foreach (var item in wanted.Schedules)
        {
            if (all.TryGetValue(item.Id, out var existing))
            {
                existing.Restore(item.Spec(), caller.UserId, now);
            }
            else
            {
                db.Schedules.Add(ScanSchedule.Create(caller.WorkspaceId, item.Spec(), caller.UserId, now, item.Id));
            }
        }

        return before;
    }

    /// <summary>
    /// Deletes what the snapshot does not have, and moves schedules whose name changes out of the way, so two schedules
    /// that swapped names do not collide on the unique index half-way.
    /// </summary>
    private async Task FreeNamesAsync(
        Dictionary<Guid, ScanSchedule> all, ScheduleSnapshot wanted, Caller caller, DateTimeOffset now, CancellationToken ct)
    {
        var names = wanted.Schedules.ToDictionary(s => s.Id, s => s.Name);
        foreach (var schedule in all.Values.Where(s => !s.Deleted))
        {
            if (!names.TryGetValue(schedule.Id, out var name))
            {
                schedule.Delete(caller.UserId, now);
            }
            else if (name != schedule.Name)
            {
                schedule.ParkName();
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
