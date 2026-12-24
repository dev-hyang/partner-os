using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Inbox;

namespace PartnerOs.Intake.Tests;

public sealed class SignalSourceRegistryTests
{
    [Fact]
    public async Task Builds_fixture_sources_from_options_and_skips_other_kinds()
    {
        var options = Options.Create(new IntakeOptions
        {
            FixtureBasePath = "eval/scenarios/s1/sources",
            Sources =
            [
                new SourceOptions { Name = "email", Kind = "fixture", Path = "email.json" },
                new SourceOptions { Name = "mail-real", Kind = "mcp" },
            ],
        });
        var registry = new SignalSourceRegistry(options, Options.Create(new BridgeOptions()), new TestHost(RepoPaths.Root), new FakeClock(DateTimeOffset.UnixEpoch));

        var source = Assert.Single(registry.Sources);
        var page = await source.PollAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("email", source.Source);
        Assert.Equal(27, page.Signals.Count);
    }

    private sealed class TestHost(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "PartnerOs.Intake.Tests";

        public string ContentRootPath { get; set; } = root;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
