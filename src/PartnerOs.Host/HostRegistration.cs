using PartnerOs.Access;
using PartnerOs.Audit;
using PartnerOs.Host.Environment;
using PartnerOs.Host.Startup;
using PartnerOs.Intake;
using PartnerOs.Persistence;
using PartnerOs.Scheduling;
using PartnerOs.SharedKernel;
using PartnerOs.Triage;

namespace PartnerOs.Host;

internal static class HostRegistration
{
    public static IServiceCollection AddPartnerOsHost(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemClock>();

        // Hosted services start in registration order: the guard must run before anything touches data.
        services.AddSingleton<EnvironmentGuardService>();
        services.AddHostedService(provider => provider.GetRequiredService<EnvironmentGuardService>());
        services.AddHostedService<MigrateOnStartupService>();

        services.AddPartnerOsPersistence(configuration);
        services.AddIntakeModule(configuration);
        services.AddTriageModule(configuration);
        services.AddSchedulingModule(configuration);
        services.AddAccessModule(configuration);
        services.AddAuditModule();
        services.AddPartnerOsTracing(configuration);
        return services;
    }
}
