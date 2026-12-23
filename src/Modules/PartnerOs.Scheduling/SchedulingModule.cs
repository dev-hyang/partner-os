using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PartnerOs.Access.Contracts;
using PartnerOs.Audit.Contracts;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Api;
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

    /// <summary>Needs <c>ISourceScanner</c> (Intake contract) and <c>IWorkspaceSettings</c> (Access contract) registered by the host.</summary>
    public static IServiceCollection AddSchedulingModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SchedulingDbContext>(Name, SchedulingDbContext.Schema);
        services.AddOptions<SchedulingOptions>().Bind(configuration.GetSection(SchedulingOptions.SectionName))
            .Validate(o => o.HasValidRetention, "Scheduling:RunRetentionDays must be 7 to 3650 and RetentionInterval at least 1 minute.")
            .Validate(o => o.HasValidUnacknowledgedCap, "Scheduling:UnacknowledgedRunCapDays must be at least RunRetentionDays and at most 3650.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<ScanQueue>();
        services.AddScoped<ISourceLockProvider, PostgresSourceLockProvider>();
        services.AddScoped<RunEventWriter>();
        services.AddScoped<ScanRunExecutor>();
        services.AddScoped<ScheduleTicker>();
        services.AddScoped<IScanService, ScanService>();
        services.AddScoped<ISourceScans, SourceScans>();
        services.AddSingleton<RunCancellation>();
        services.AddScoped<ScheduleReader>();
        services.AddScoped<ScheduleCommands>();
        services.AddScoped<ScheduleLedger>();
        services.AddScoped<IScheduleSettings, ScheduleRestorer>();
        services.AddScoped<RunReader>();
        services.AddScoped<RunCommands>();
        services.AddScoped<RunRetention>();
        services.AddSingleton<IRunRetentionLimits, RunRetentionLimits>();
        services.AddIntegrationEvent<AuditRequested>(AuditRequested.EventName);
        services.AddIntegrationEvent<SettingsChanged>(SettingsChanged.EventName);

        services.AddHostedService<ScanRunWorker>();
        services.AddHostedService<SchedulerService>();
        services.AddHostedService<RunRetentionService>();
        return services;
    }

    /// <summary>Maps the schedules and run log endpoints on the API group (PRD S1 §5.4, ADR-0019 pattern).</summary>
    public static IEndpointRouteBuilder MapSchedulingEndpoints(this IEndpointRouteBuilder api)
    {
        SchedulingEndpoints.Map(api);
        return api;
    }
}
