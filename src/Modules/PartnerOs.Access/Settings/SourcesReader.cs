using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.Access.Settings;

/// <param name="LastScan">Null when no scan of it is in the run log.</param>
internal sealed record SourceView(string Name, bool Enabled, SourceLastScan? LastScan);

/// <param name="Version">Sent back with a save or restore; 0 while nobody has changed a switch.</param>
internal sealed record SourcesView(int Version, IReadOnlyList<SourceView> Sources);

internal sealed record MemberView(string UserId, string Role, DateTimeOffset JoinedAt);

internal sealed record MembersView(IReadOnlyList<MemberView> Members);

/// <summary>The Sources and Members tabs (PRD S1 §5.6). Neither view has a connection detail or a credential.</summary>
internal sealed class SourcesReader(AccessDbContext db, IWorkspaceSettings settings, ISourceScans scans)
{
    public async Task<SourcesView> SourcesAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var latest = await db.LatestSettingsAsync(workspaceId, SettingsTabs.Sources, cancellationToken).ConfigureAwait(false);
        var off = await settings.TurnedOffSourcesAsync(workspaceId, cancellationToken).ConfigureAwait(false);
        var last = await scans.LatestAsync(workspaceId, cancellationToken).ConfigureAwait(false);
        return new SourcesView(
            latest?.Version ?? 0, scans.Sources.Select(name => new SourceView(name, !off.Contains(name), last.GetValueOrDefault(name))).ToList());
    }

    public async Task<MembersView> MembersAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var members = await db.Members.AsNoTracking().Where(m => m.WorkspaceId == workspaceId)
            .OrderBy(m => m.JoinedAt).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new MembersView(members.Select(m => new MemberView(m.UserId, m.Role.ToString(), m.JoinedAt)).ToList());
    }
}
