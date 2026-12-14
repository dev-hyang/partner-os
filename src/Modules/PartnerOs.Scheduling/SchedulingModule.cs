using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PartnerOs.Persistence;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.RunLog;
using PartnerOs.Scheduling.Runs;
using PartnerOs.Scheduling.Scheduler;

namespace PartnerOs.Scheduling;

/// <summary>Entry point of the Scheduling module: the only public type of the module assembly.</summary>
public static class SchedulingModule
{
    public const string Name = "scheduling";

    /// <summary>Needs an <c>ISourceScanner</c> (Intake contract) registered by the host.</summary>
    public static IServiceCollection AddSchedulingModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SchedulingDbContext>(Name, SchedulingDbContext.Schema);
        services.Configure<SchedulingOptions>(configuration.GetSection(SchedulingOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<ScanQueue>();
        services.AddScoped<ISourceLockProvider, PostgresSourceLockProvider>();
        services.AddScoped<RunEventWriter>();
        services.AddScoped<ScanRunExecutor>();
        services.AddScoped<ScheduleTicker>();
        services.AddScoped<IScanService, ScanService>();

        services.AddHostedService<ScanRunWorker>();
        services.AddHostedService<SchedulerService>();
        return services;
    }
}
