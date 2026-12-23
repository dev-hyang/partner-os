using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Turns committed schedule changes into numbered snapshots for the settings history (ADR-0020). Call
/// <see cref="LockAsync"/> first and <see cref="RecordAsync"/> last, in one transaction: the row lock makes changes in
/// a workspace queue up, so a snapshot always holds exactly the changes up to its revision.
/// </summary>
internal sealed class ScheduleLedger(SchedulingDbContext db, IntegrationEventRegistry events)
{
    public async Task<ScheduleState> LockAsync(Guid workspaceId, CancellationToken ct)
    {
        var created = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO scheduling.schedule_states (workspace_id, revision) VALUES ({workspaceId}, 0) ON CONFLICT DO NOTHING", ct).ConfigureAwait(false);
        var state = (await db.ScheduleStates
            .FromSql($"SELECT * FROM scheduling.schedule_states WHERE workspace_id = {workspaceId} FOR UPDATE")
            .ToListAsync(ct).ConfigureAwait(false)).Single();
        if (created == 1)
        {
            await PublishBaselineAsync(state, ct).ConfigureAwait(false);
        }

        return state;
    }

    /// <summary>Saves the pending schedule changes, raises the revision and queues the new snapshot.</summary>
    public async Task RecordAsync(ScheduleState state, Caller caller, DateTimeOffset now, int? restoredVersion, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        state.Advance();
        var live = await LiveAsync(state.WorkspaceId, ct).ConfigureAwait(false);
        Publish(state, $"user:{caller.UserId}", now, live, restoredVersion);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Schedules saved before versioning existed become revision 0, credited to their last editor, so the first
    /// versioned change can be undone too.
    /// </summary>
    private async Task PublishBaselineAsync(ScheduleState state, CancellationToken ct)
    {
        var live = await LiveAsync(state.WorkspaceId, ct).ConfigureAwait(false);
        if (live.MaxBy(s => s.UpdatedAt) is { } newest)
        {
            Publish(state, $"user:{newest.UpdatedBy}", newest.UpdatedAt, live, restoredVersion: null);
        }
    }

    private Task<List<ScanSchedule>> LiveAsync(Guid workspaceId, CancellationToken ct) =>
        db.Schedules.AsNoTracking().Where(s => s.WorkspaceId == workspaceId).ToListAsync(ct);

    private void Publish(ScheduleState state, string actor, DateTimeOffset at, List<ScanSchedule> live, int? restoredVersion) =>
        db.AddIntegrationEvent(events, new SettingsChanged(
            Guid.CreateVersion7(), state.WorkspaceId, at, SettingsTabs.Schedules, state.Revision, actor,
            ScheduleSnapshot.Of(live).ToJson(), restoredVersion));
}
