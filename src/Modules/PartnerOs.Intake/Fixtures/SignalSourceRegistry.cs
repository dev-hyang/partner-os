using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Inbox;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Fixtures;

/// <summary>
/// The sources this instance polls, built from configuration: fixtures, and the connector bridge's inbox folders in the
/// work instance (ADR-0022). Other kinds come from private adapter packages (ADR-0005) and are skipped here.
/// </summary>
internal sealed class SignalSourceRegistry(
    IOptions<IntakeOptions> options, IOptions<BridgeOptions> bridge, IHostEnvironment host, IClock clock)
{
    private readonly Lazy<IReadOnlyList<ISignalSource>> sources = new(() =>
        options.Value.Sources.Select(s => Create(s, options.Value, bridge, host.ContentRootPath, clock)).OfType<ISignalSource>().ToList());

    public IReadOnlyList<ISignalSource> Sources => sources.Value;

    public ISignalSource? Find(string name) =>
        sources.Value.FirstOrDefault(s => string.Equals(s.Source, name, StringComparison.Ordinal));

    private static ISignalSource? Create(
        SourceOptions source, IntakeOptions options, IOptions<BridgeOptions> bridge, string contentRoot, IClock clock) => source.Kind switch
    {
        SignalOrigins.Fixture => new FixtureSource(
            source.Name, FixturePaths.Resolve(contentRoot, options.FixtureBasePath, source.Path), clock, source.PageSize),
        SignalOrigins.DropFolder => new DropFolderSource(source.Name, bridge.Value, clock),
        _ => null,
    };
}
