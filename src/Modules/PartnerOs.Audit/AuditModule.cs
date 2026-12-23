using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Audit.Api;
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
        services.AddScoped<AuditReader>();
        return services;
    }

    /// <summary>Maps the audit trail's read endpoint on the API group (CR-011).</summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        AuditEndpoints.Map(api);
        return api;
    }
}
