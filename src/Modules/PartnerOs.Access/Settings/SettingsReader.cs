using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.Access.Settings;

/// <param name="Version">Sent back with a save or restore; 0 while the tab still has its defaults.</param>
internal sealed record GeneralView(
    int Version, string? ChangedBy, DateTimeOffset? ChangedAt, GeneralSettings Document, int MinRetentionDays, int MaxRetentionDays);

/// <param name="Revision">The owning module's revision, which runs record; null for documents Access owns.</param>
/// <param name="RestoredFrom">The version this one brought back.</param>
internal sealed record VersionView(
    int Version, int? Revision, string ChangedBy, DateTimeOffset ChangedAt, int? RestoredFrom, JsonElement Changes);

internal sealed record VersionsView(IReadOnlyList<VersionView> Versions);

/// <summary>Settings documents and their history (PRD S1 §5.6, US-9).</summary>
internal sealed class SettingsReader(AccessDbContext db, IRunRetentionLimits limits) : IWorkspaceSettings
{
    public const int HistorySize = 50;

    public async Task<GeneralSettings?> GeneralAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await db.LatestSettingsAsync(workspaceId, SettingsTabs.General, cancellationToken).ConfigureAwait(false) is { } latest
            ? GeneralDocument.Parse(latest.Snapshot)
            : null;

    /// <summary>Throws when the stored document cannot be read: better no scan than one of a source someone turned off.</summary>
    public async Task<IReadOnlySet<string>> TurnedOffSourcesAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var latest = await db.LatestSettingsAsync(workspaceId, SettingsTabs.Sources, cancellationToken).ConfigureAwait(false);
        if (latest is null)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var document = SourcesDocument.Parse(latest.Snapshot) ?? throw new InvalidOperationException("The stored Sources settings cannot be read.");
        return document.Sources.Where(s => !s.Enabled).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<GeneralView> GeneralViewAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var latest = await db.LatestSettingsAsync(workspaceId, SettingsTabs.General, cancellationToken).ConfigureAwait(false);
        var document = latest is null ? null : GeneralDocument.Parse(latest.Snapshot);
        return new GeneralView(
            latest?.Version ?? 0, latest?.ChangedBy, latest?.ChangedAt, document ?? GeneralDocument.Default(limits), limits.MinDays, limits.MaxDays);
    }

    /// <summary>The newest versions first, at most <see cref="HistorySize"/>.</summary>
    public async Task<VersionsView> VersionsAsync(Guid workspaceId, string tab, CancellationToken cancellationToken)
    {
        var rows = await db.SettingsVersions.AsNoTracking().Where(v => v.WorkspaceId == workspaceId && v.Tab == tab)
            .OrderByDescending(v => v.Version).Take(HistorySize)
            .Select(v => new { v.Version, v.SourceRevision, v.ChangedBy, v.ChangedAt, v.RestoredFrom, v.Diff })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new VersionsView(rows
            .Select(v => new VersionView(v.Version, v.SourceRevision, v.ChangedBy, v.ChangedAt, v.RestoredFrom, JsonSerializer.Deserialize<JsonElement>(v.Diff)))
            .ToList());
    }
}
