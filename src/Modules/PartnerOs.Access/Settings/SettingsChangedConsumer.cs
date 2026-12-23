using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Settings;

/// <summary>
/// Stores another module's snapshot as the tab's next version (ADR-0020 condition 1). Delivery is at-least-once and can
/// be out of order: an event at or below the newest revision stored is ignored. Two deliveries at once collide on the
/// unique index; the loser fails, the outbox retries it, and it then sees the newer revision.
/// </summary>
internal sealed class SettingsChangedConsumer(AccessDbContext db) : IIntegrationEventConsumer<SettingsChanged>
{
    public async Task HandleAsync(SettingsChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var latest = await db.LatestSettingsAsync(integrationEvent.WorkspaceId, integrationEvent.Tab, cancellationToken).ConfigureAwait(false);
        if (latest?.SourceRevision >= integrationEvent.Revision)
        {
            return;
        }

        db.SettingsVersions.Add(SettingsVersion.After(
            latest, integrationEvent.WorkspaceId, integrationEvent.Tab, integrationEvent.Snapshot,
            SettingsDiff.ToJson(SettingsDiff.Between(latest?.Snapshot, integrationEvent.Snapshot)),
            integrationEvent.Actor, integrationEvent.OccurredAt, integrationEvent.Revision, integrationEvent.RestoredVersion));
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // The dispatcher hands one scope to a whole batch: a failed row must not be saved again with the next event.
            db.ChangeTracker.Clear();
        }
    }
}
