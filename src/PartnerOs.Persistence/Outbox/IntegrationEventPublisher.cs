using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;

namespace PartnerOs.Persistence.Outbox;

/// <summary>In-process delivery of a stored event to every registered handler (ADR-0002 §3).</summary>
public sealed class IntegrationEventPublisher(IServiceProvider services, IntegrationEventRegistry registry)
{
    private static readonly MethodInfo PublishTypedMethod =
        typeof(IntegrationEventPublisher).GetMethod(nameof(PublishTypedAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public Task PublishAsync(string eventName, string payload, CancellationToken cancellationToken)
    {
        var eventType = registry.TypeOf(eventName)
            ?? throw new InvalidOperationException($"Unknown integration event '{eventName}'.");
        var integrationEvent = JsonSerializer.Deserialize(payload, eventType)
            ?? throw new InvalidOperationException($"Empty payload for '{eventName}'.");
        var publish = PublishTypedMethod.MakeGenericMethod(eventType);
        return (Task)publish.Invoke(this, [integrationEvent, cancellationToken])!;
    }

    private async Task PublishTypedAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        foreach (var handler in services.GetServices<IIntegrationEventConsumer<TEvent>>())
        {
            await handler.HandleAsync(integrationEvent, cancellationToken);
        }
    }
}
