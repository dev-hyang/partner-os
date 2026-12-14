using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Persistence;

namespace PartnerOs.Scheduling;

/// <summary>Entry point of the Scheduling module: the only public type of the module assembly.</summary>
public static class SchedulingModule
{
    public const string Name = "scheduling";

    public static IServiceCollection AddSchedulingModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<SchedulingDbContext>(Name, SchedulingDbContext.Schema);
        return services;
    }
}
