using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Persistence;

public static class PersistenceRegistration
{
    /// <summary>Database options, the event registry and publisher, and the outbox dispatcher worker.</summary>
    public static IServiceCollection AddPartnerOsPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddIntegrationEventRegistry();
        services.AddScoped<IntegrationEventPublisher>();
        services.AddHostedService<OutboxDispatcher>();
        return services;
    }
}
