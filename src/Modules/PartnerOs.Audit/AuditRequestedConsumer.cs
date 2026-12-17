using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Audit.Contracts;
using PartnerOs.Audit.Domain;
using PartnerOs.Audit.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Audit;

/// <summary>
/// Writes the audit row another module asked for (ADR-0019 §4). Delivery is at-least-once, so the row takes the
/// event's id: a second delivery, even one that overlaps the first, changes nothing.
/// </summary>
internal sealed class AuditRequestedConsumer(AuditDbContext db) : IIntegrationEventConsumer<AuditRequested>
{
    public async Task HandleAsync(AuditRequested integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (await db.Events.AnyAsync(e => e.Id == integrationEvent.EventId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        db.Events.Add(AuditEvent.Record(
            integrationEvent.WorkspaceId,
            integrationEvent.Actor,
            integrationEvent.Action,
            integrationEvent.Target,
            integrationEvent.Level,
            Decision(integrationEvent.Decision),
            integrationEvent.OccurredAt,
            integrationEvent.TraceId,
            id: integrationEvent.EventId,
            before: integrationEvent.Before,
            after: integrationEvent.After));
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two deliveries of the same event overlapped and the other one wrote the row first: nothing left to do.
        }
    }

    private static AuditDecision Decision(string value) => value switch
    {
        "allow" => AuditDecision.Allow,
        "deny" => AuditDecision.Deny,
        "needs_approval" => AuditDecision.NeedsApproval,
        _ => throw new ArgumentException($"Unknown audit decision '{value}'.", nameof(value)),
    };
}
