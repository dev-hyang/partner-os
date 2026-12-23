using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Settings;

internal enum SettingsStatus
{
    Saved,
    Invalid,
    NotFound,
    Stale,
}

internal sealed record SettingsOutcome(SettingsStatus Status, string? Problem = null);

internal sealed record SettingsCaller(Guid WorkspaceId, string UserId, string? TraceId);

/// <summary>
/// Saves and restores settings (PRD S1 US-9, ADR-0010 §3). Every save names the version it was based on; a newer one
/// is a conflict. A document Access owns is saved here with its audit; the Schedules tab is restored by Scheduling,
/// which owns the rows (ADR-0020).
/// </summary>
internal sealed class SettingsCommands(
    AccessDbContext db, IntegrationEventRegistry events, IClock clock, IRunRetentionLimits limits, IScheduleSettings schedules,
    ISourceScans scans)
{
    /// <param name="tab">A tab whose document Access owns: General or Sources.</param>
    public Task<SettingsOutcome> SaveAsync(SettingsCaller caller, string tab, int baseVersion, string json, CancellationToken ct) =>
        StoreAsync(caller, tab, baseVersion, json, restoredFrom: null, ct);

    public async Task<SettingsOutcome> RestoreAsync(SettingsCaller caller, string tab, int version, int baseVersion, CancellationToken ct)
    {
        var rows = await db.SettingsVersions.AsNoTracking()
            .Where(v => v.WorkspaceId == caller.WorkspaceId && v.Tab == tab && (v.Version == version || v.Version == baseVersion))
            .ToDictionaryAsync(v => v.Version, ct).ConfigureAwait(false);
        if (!rows.TryGetValue(version, out var wanted) || !rows.TryGetValue(baseVersion, out var seen))
        {
            return new SettingsOutcome(SettingsStatus.NotFound);
        }

        return tab == SettingsTabs.Schedules
            ? await RestoreSchedulesAsync(caller, wanted, seen, ct).ConfigureAwait(false)
            : await StoreAsync(caller, tab, baseVersion, wanted.Snapshot, version, ct).ConfigureAwait(false);
    }

    /// <summary>The new version arrives through the outbox, like any other schedule change.</summary>
    private async Task<SettingsOutcome> RestoreSchedulesAsync(SettingsCaller caller, SettingsVersion wanted, SettingsVersion seen, CancellationToken ct)
    {
        var result = await schedules.RestoreAsync(
            new ScheduleRestore(caller.WorkspaceId, caller.UserId, seen.SourceRevision ?? 0, wanted.Version, wanted.Snapshot, caller.TraceId), ct).ConfigureAwait(false);
        return result.Status switch
        {
            ScheduleRestoreStatus.Restored => new SettingsOutcome(SettingsStatus.Saved),
            ScheduleRestoreStatus.Stale => new SettingsOutcome(SettingsStatus.Stale),
            _ => new SettingsOutcome(SettingsStatus.Invalid, result.Problem),
        };
    }

    private async Task<SettingsOutcome> StoreAsync(SettingsCaller caller, string tab, int baseVersion, string json, int? restoredFrom, CancellationToken ct)
    {
        var latest = await db.LatestSettingsAsync(caller.WorkspaceId, tab, ct).ConfigureAwait(false);
        var prepared = tab == SettingsTabs.Sources
            ? SourcesDocument.Prepare(json, latest?.Snapshot ?? Defaults(tab), scans.Sources, restoring: restoredFrom is not null)
            : GeneralDocument.Prepare(json, limits);
        if (prepared.Json is null)
        {
            return new SettingsOutcome(SettingsStatus.Invalid, prepared.Problem);
        }

        if ((latest?.Version ?? 0) != baseVersion)
        {
            return new SettingsOutcome(SettingsStatus.Stale);
        }

        AddVersion(caller, latest ?? AddDefaults(caller.WorkspaceId, tab), prepared.Json, restoredFrom);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new SettingsOutcome(SettingsStatus.Stale);
        }

        return new SettingsOutcome(SettingsStatus.Saved);
    }

    /// <summary>The defaults become version 1 with the first save, so that save can be undone like any other.</summary>
    private SettingsVersion AddDefaults(Guid workspaceId, string tab)
    {
        var json = Defaults(tab);
        var version = SettingsVersion.After(
            null, workspaceId, tab, json, SettingsDiff.ToJson(SettingsDiff.Between(null, json)), "system", clock.UtcNow);
        db.SettingsVersions.Add(version);
        return version;
    }

    private string Defaults(string tab) => tab == SettingsTabs.Sources
        ? SourcesDocument.Default(scans.Sources)
        : GeneralDocument.ToJson(GeneralDocument.Default(limits));

    private void AddVersion(SettingsCaller caller, SettingsVersion previous, string json, int? restoredFrom)
    {
        var now = clock.UtcNow;
        var actor = $"user:{caller.UserId}";
        var changes = SettingsDiff.Between(previous.Snapshot, json);
        db.SettingsVersions.Add(SettingsVersion.After(
            previous, caller.WorkspaceId, previous.Tab, json, SettingsDiff.ToJson(changes), actor, now, restoredFrom: restoredFrom));
        db.AddIntegrationEvent(events, new AuditRequested(
            Guid.CreateVersion7(), caller.WorkspaceId, now, actor, restoredFrom is null ? "settings.save" : "settings.restore",
            $"settings:{previous.Tab}", Level: 1, Decision: "allow",
            Before: JsonSerializer.Serialize(changes.ToDictionary(c => c.Path, c => c.Before)),
            After: JsonSerializer.Serialize(changes.ToDictionary(c => c.Path, c => c.After)),
            caller.TraceId));
    }
}
