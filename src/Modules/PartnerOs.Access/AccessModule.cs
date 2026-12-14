using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Persistence;
using PartnerOs.Persistence;

namespace PartnerOs.Access;

/// <summary>Entry point of the Access module: the only public type of the module assembly.</summary>
public static class AccessModule
{
    public const string Name = "access";

    public static IServiceCollection AddAccessModule(this IServiceCollection services)
    {
        services.AddModuleDbContext<AccessDbContext>(Name, AccessDbContext.Schema);
        return services;
    }
}
