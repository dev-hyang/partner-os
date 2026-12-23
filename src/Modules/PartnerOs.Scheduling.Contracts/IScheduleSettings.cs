namespace PartnerOs.Scheduling.Contracts;

/// <summary>
/// Restores an earlier Schedules snapshot (ADR-0020 condition 2). Access keeps the versions and checks that the caller
/// is an Owner; Scheduling validates and applies the snapshot, all or nothing, and audits it.
/// </summary>
public interface IScheduleSettings
{
    Task<ScheduleRestoreResult> RestoreAsync(ScheduleRestore restore, CancellationToken cancellationToken);
}

/// <param name="BaseRevision">The schedule revision the person was looking at; anything newer in Scheduling is a conflict.</param>
/// <param name="Version">The settings version being restored, for the audit and the new version.</param>
/// <param name="Snapshot">That version's snapshot, as Scheduling published it.</param>
public sealed record ScheduleRestore(
    Guid WorkspaceId, string UserId, int BaseRevision, int Version, string Snapshot, string? TraceId = null);

public enum ScheduleRestoreStatus
{
    Restored,

    /// <summary>The schedules changed after <see cref="ScheduleRestore.BaseRevision"/>; nothing was applied.</summary>
    Stale,

    /// <summary>A schedule in the snapshot can no longer be saved; nothing was applied.</summary>
    Invalid,
}

/// <param name="Revision">The new revision when restored, the current one when stale.</param>
/// <param name="Problem">Which schedule and field is invalid.</param>
public sealed record ScheduleRestoreResult(ScheduleRestoreStatus Status, int? Revision = null, string? Problem = null);
