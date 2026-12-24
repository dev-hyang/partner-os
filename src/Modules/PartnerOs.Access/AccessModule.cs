using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Authorization;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Access.Settings;
using PartnerOs.Audit.Contracts;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access;

/// <summary>Entry point of the Access module: the only public type of the module assembly.</summary>
public static class AccessModule
{
    public const string Name = "access";

    /// <summary>The rate-limit policy the host registers for sign-in attempts.</summary>
    public const string SignInRateLimit = "sign-in";

    /// <summary>Needs <c>IScheduleSettings</c>, <c>ISourceScans</c> and <c>IRunRetentionLimits</c> (Scheduling contracts) registered by the host.</summary>
    public static IServiceCollection AddAccessModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<AccessDbContext>(Name, AccessDbContext.Schema);
        services.AddSingleton(_ =>
        {
            var options = new LocalAccountOptions();
            configuration.GetSection(LocalAccountOptions.Section).Bind(options);
            return new LocalAccount(options);
        });
        services.AddScoped<IAuthorizer, MemberAuthorizer>();
        services.AddScoped<SettingsReader>();
        services.AddScoped<IWorkspaceSettings>(provider => provider.GetRequiredService<SettingsReader>());
        services.AddScoped<SourcesReader>();
        services.AddScoped<SettingsCommands>();
        services.AddScoped<IIntegrationEventConsumer<SettingsChanged>, SettingsChangedConsumer>();
        services.AddIntegrationEvent<SettingsChanged>(SettingsChanged.EventName);
        services.AddIntegrationEvent<AuditRequested>(AuditRequested.EventName);
        return services;
    }

    /// <summary>Maps <c>/session</c>, <c>/antiforgery</c>, <c>/me/capabilities</c> and <c>/settings</c> on the API group.</summary>
    public static IEndpointRouteBuilder MapAccessEndpoints(this IEndpointRouteBuilder api)
    {
        AccessEndpoints.Map(api);
        SettingsEndpoints.Map(api);
        return api;
    }

    /// <summary>For the host's cookie options: ends a session whose account or membership is gone (cookie cleared, 401).</summary>
    public static Task ValidateSessionAsync(CookieValidatePrincipalContext context) => SessionCheck.ValidateAsync(context);

    /// <summary>Prints a hash for <c>Auth:LocalAccount:PasswordHash</c>; the password itself is never stored.</summary>
    public static string HashPassword(string password) => LocalAccount.Hash(password);
}
