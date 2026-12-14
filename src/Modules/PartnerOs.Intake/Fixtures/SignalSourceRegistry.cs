using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Fixtures;

/// <summary>
/// The sources this instance polls, built from configuration. Only fixture adapters exist in this
/// repository (ADR-0005); other kinds come from private adapter packages and are skipped here.
/// </summary>
internal sealed class SignalSourceRegistry(IOptions<IntakeOptions> options, IHostEnvironment host, IClock clock)
{
    private readonly Lazy<IReadOnlyList<ISignalSource>> sources = new(() => Build(options.Value, host.ContentRootPath, clock));

    public IReadOnlyList<ISignalSource> Sources => sources.Value;

    public ISignalSource? Find(string name) =>
        sources.Value.FirstOrDefault(s => string.Equals(s.Source, name, StringComparison.Ordinal));

    private static List<ISignalSource> Build(IntakeOptions options, string contentRoot, IClock clock) =>
        options.Sources
            .Where(s => s.Kind == SignalOrigins.Fixture)
            .Select(s => (ISignalSource)new FixtureSource(
                s.Name, FixturePaths.Resolve(contentRoot, options.FixtureBasePath, s.Path), clock, s.PageSize))
            .ToList();
}
