using PartnerOs.Host.Environment;
using PartnerOs.Persistence;

namespace PartnerOs.Host.Health;

internal sealed record ModuleHealth(string Module, string Database);

internal sealed record HealthReport(string Status, string Environment, IReadOnlyList<ModuleHealth> Modules);

internal static class HealthEndpoint
{
    public const string InstanceHeader = "X-PartnerOs-Instance";

    /// <summary>GET /health: the instance name and whether each module's database answers.</summary>
    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", async (IConfiguration configuration, IEnumerable<IModuleDatabase> databases, CancellationToken ct) =>
        {
            var modules = new List<ModuleHealth>();
            foreach (var database in databases)
            {
                modules.Add(new ModuleHealth(database.ModuleName, await ProbeAsync(database, ct) ? "ok" : "unreachable"));
            }

            var healthy = modules.TrueForAll(m => m.Database == "ok");
            var report = new HealthReport(healthy ? "ok" : "degraded", InstanceName(configuration), modules);
            return Results.Json(report, statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        });
        return endpoints;
    }

    /// <summary>Every response names its instance, so a client can always tell demo from work (ADR-0011 §5).</summary>
    public static IApplicationBuilder UseInstanceHeader(this IApplicationBuilder app)
    {
        var configuration = app.ApplicationServices.GetRequiredService<IConfiguration>();
        return app.Use((context, next) =>
        {
            context.Response.Headers[InstanceHeader] = InstanceName(configuration);
            return next(context);
        });
    }

    private static string InstanceName(IConfiguration configuration) =>
        configuration[EnvironmentGuard.VariableName] ?? "unknown";

    private static async Task<bool> ProbeAsync(IModuleDatabase database, CancellationToken ct)
    {
        try
        {
            return await database.CanConnectAsync(ct);
        }
#pragma warning disable CA1031 // Health reports the failure instead of throwing.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
