using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;

namespace PartnerOs.Persistence.Outbox;

/// <summary>
/// Maps stable event names to CLR types. The dispatcher only deserializes registered types,
/// so a row in the outbox can never make the app load an arbitrary type.
/// </summary>
public sealed class IntegrationEventRegistry
{
    private readonly Dictionary<string, Type> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, string> byType = [];

    /// <summary>Registers a name once. The publisher and the consumer may both register it; a clash still throws.</summary>
    public void Register<TEvent>(string name)
        where TEvent : IIntegrationEvent
    {
        if (byName.TryGetValue(name, out var known) && known == typeof(TEvent))
        {
            return;
        }

        byName.Add(name, typeof(TEvent));
        byType.Add(typeof(TEvent), name);
    }

    public string NameOf(Type eventType) =>
        byType.TryGetValue(eventType, out var name)
            ? name
            : throw new InvalidOperationException($"Integration event {eventType.Name} is not registered.");

    public Type? TypeOf(string name) => byName.GetValueOrDefault(name);
}

public static class IntegrationEventRegistration
{
    /// <summary>Registers an event type under a stable name in the single app-wide registry.</summary>
    public static IServiceCollection AddIntegrationEvent<TEvent>(this IServiceCollection services, string name)
        where TEvent : IIntegrationEvent
    {
        services.AddIntegrationEventRegistry().Register<TEvent>(name);
        return services;
    }

    public static IntegrationEventRegistry AddIntegrationEventRegistry(this IServiceCollection services)
    {
        var existing = services
            .Where(d => d.ServiceType == typeof(IntegrationEventRegistry))
            .Select(d => d.ImplementationInstance)
            .OfType<IntegrationEventRegistry>()
            .FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }

        var registry = new IntegrationEventRegistry();
        services.AddSingleton(registry);
        return registry;
    }
}
