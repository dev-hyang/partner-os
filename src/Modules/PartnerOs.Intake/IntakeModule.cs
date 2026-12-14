using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Persistence;
using PartnerOs.Persistence;

namespace PartnerOs.Intake;

/// <summary>Entry point of the Intake module: the only public type besides its contracts.</summary>
public static class IntakeModule
{
    public const string Name = "intake";

    public static IServiceCollection AddIntakeModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IntakeDbContext>(Name, IntakeDbContext.Schema);
        services.AddScoped<IIntakeSeedProbe, IntakeSeedProbe>();

        // Bound lazily: sources are built from the final configuration when first resolved.
        services.Configure<IntakeOptions>(configuration.GetSection(IntakeOptions.SectionName));
        services.AddSingleton<SignalSourceRegistry>();

        return services;
    }
}
