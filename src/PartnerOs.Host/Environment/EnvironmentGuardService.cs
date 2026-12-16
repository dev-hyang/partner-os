using PartnerOs.Intake.Contracts;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Host.Environment;

/// <summary>Runs the guard before any other hosted service; a violation stops the host (fail closed).</summary>
internal sealed class EnvironmentGuardService(
    IConfiguration configuration, IServiceScopeFactory scopes, ILogger<EnvironmentGuardService> logger) : IHostedService
{
    public InstanceKind Instance { get; private set; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var environment = configuration[EnvironmentGuard.VariableName];
        var sources = configuration.GetSection("Intake:Sources").GetChildren()
            .Select(s => new ConfiguredSource(s["Name"] ?? s.Key, s["Kind"] ?? string.Empty))
            .ToList();

        // Only work needs the database probe; a probe failure there propagates and stops the host.
        var seedFound = EnvironmentGuard.TryParse(environment, out var kind) && kind == InstanceKind.Work
            && await ProbeFixtureSeedAsync(cancellationToken);

        IReadOnlyList<OutboundModel> models;
        using (var scope = scopes.CreateScope())
        {
            models = scope.ServiceProvider.GetService<IOutboundModels>()?.List() ?? [];
        }

        var approved = configuration.GetSection("Ai:ApprovedEndpoints").Get<string[]>() ?? [];
        var violations = EnvironmentGuard.Violations(new GuardInput(environment, sources, seedFound, models, approved));
        if (violations.Count > 0)
        {
            throw new EnvironmentGuardException(string.Join(" ", violations));
        }

        Instance = kind;
        HostLog.InstanceStarted(logger, kind);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<bool> ProbeFixtureSeedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var probe = scope.ServiceProvider.GetRequiredService<IIntakeSeedProbe>();
        return await probe.HasFixtureSignalsAsync(cancellationToken);
    }
}
