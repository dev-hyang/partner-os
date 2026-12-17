using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Audit.Contracts;
using PartnerOs.Audit.Persistence;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;

namespace PartnerOs.Audit;

/// <summary>Entry point of the Audit module: the only public type of the module assembly.</summary>
public static class AuditModule
{
    public const string Name = "audit";

    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<AuditDbContext>(Name, AuditDbContext.Schema);
        services.AddIntegrationEvent<AuditRequested>(AuditRequested.EventName);
        services.AddScoped<IIntegrationEventConsumer<AuditRequested>, AuditRequestedConsumer>();
        return services;
    }
}
