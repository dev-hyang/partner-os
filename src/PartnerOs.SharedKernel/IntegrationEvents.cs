namespace PartnerOs.SharedKernel;

/// <summary>An event a module publishes to other modules through the transactional outbox (ADR-0002, ADR-0013).</summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    Guid WorkspaceId { get; }

    DateTimeOffset OccurredAt { get; }
}

/// <summary>Handles one integration event type. Delivery is at-least-once, so handlers must be idempotent.</summary>
public interface IIntegrationEventConsumer<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
