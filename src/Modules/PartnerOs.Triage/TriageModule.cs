using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Triage.Persistence;
using PartnerOs.Persistence;

namespace PartnerOs.Triage;

/// <summary>Entry point of the Triage module: the only public type of the module assembly.</summary>
public static class TriageModule
{
    public const string Name = "triage";

    public static IServiceCollection AddTriageModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<TriageDbContext>(Name, TriageDbContext.Schema);
        return services;
    }
}
