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

        // Work only: the demo refuses the source kind itself and must not create folders.
        IReadOnlyList<string> readable = kind == InstanceKind.Work ? ReadableInboxFolders() : [];

        var approved = configuration.GetSection("Ai:ApprovedEndpoints").Get<string[]>() ?? [];
        var violations = EnvironmentGuard.Violations(new GuardInput(environment, sources, seedFound, models, approved, ListenUrls(), readable));
        if (violations.Count > 0)
        {
            throw new EnvironmentGuardException(string.Join(" ", violations));
        }

        Instance = kind;
        HostLog.InstanceStarted(logger, kind);
    }

    /// <summary>The configured "urls" (or ASPNETCORE_URLS) and Kestrel endpoints; unset means localhost.</summary>
    private List<string> ListenUrls()
    {
        var urls = (configuration["urls"] ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        urls.AddRange(configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(e => e["Url"]).OfType<string>());
        return urls;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private IReadOnlyList<string> ReadableInboxFolders()
    {
        using var scope = scopes.CreateScope();
        return scope.ServiceProvider.GetService<IInboxStatus>()?.FoldersOthersCanRead() ?? [];
    }

    private async Task<bool> ProbeFixtureSeedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var probe = scope.ServiceProvider.GetRequiredService<IIntakeSeedProbe>();
        return await probe.HasFixtureSignalsAsync(cancellationToken);
    }
}
