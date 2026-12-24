using PartnerOs.Host.Environment;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Host.Tests;

/// <summary>Rules of the PARTNEROS_ENV guard (ADR-0011 §5).</summary>
public sealed class EnvironmentGuardTests
{
    private static readonly ConfiguredSource Fixture = new("email", "fixture");
    private static readonly ConfiguredSource Mcp = new("mail", "mcp");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("prod")]
    [InlineData("Demo")]
    public void Missing_or_unknown_environment_refuses_to_start(string? environment)
    {
        var violations = EnvironmentGuard.Violations(new GuardInput(environment, [], false));

        Assert.Single(violations);
    }

    [Fact]
    public void Demo_with_fixture_sources_only_starts()
    {
        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("demo", [Fixture], false)));
    }

    [Fact]
    public void Demo_with_a_non_fixture_source_refuses_to_start()
    {
        var violations = EnvironmentGuard.Violations(new GuardInput("demo", [Fixture, Mcp], false));

        Assert.Contains("mail", Assert.Single(violations), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_work_accepts_a_drop_folder_source()
    {
        ConfiguredSource[] sources = [new("email", "drop-folder")];

        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("work", sources, false)));
        Assert.Contains("email", Assert.Single(EnvironmentGuard.Violations(new GuardInput("demo", sources, false))), StringComparison.Ordinal);
    }

    [Fact]
    public void Work_refuses_to_start_when_others_can_read_the_inbox()
    {
        var violations = EnvironmentGuard.Violations(new GuardInput("work", [], false, ReadableInboxFolders: ["C:/inbox/email"]));

        Assert.Contains("C:/inbox/email", Assert.Single(violations), StringComparison.Ordinal);
    }

    [Fact]
    public void Work_with_a_fixture_source_refuses_to_start()
    {
        Assert.Single(EnvironmentGuard.Violations(new GuardInput("work", [Fixture, Mcp], false)));
    }

    [Fact]
    public void Work_that_finds_the_fixture_seed_refuses_to_start()
    {
        var violations = EnvironmentGuard.Violations(new GuardInput("work", [Mcp], FixtureSeedFound: true));

        Assert.Contains("fixture", Assert.Single(violations), StringComparison.Ordinal);
    }

    [Fact]
    public void Work_with_real_sources_and_no_seed_starts()
    {
        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("work", [Mcp], false)));
    }

    [Theory]
    [InlineData(true, true, 0)]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 2)]
    public void Work_sends_off_the_device_only_redacted_and_to_an_approved_endpoint(bool redacted, bool approved, int expected)
    {
        var model = new OutboundModel("classifier", "gateway", "openai-compatible", Local: false, Redacted: redacted);
        var input = new GuardInput("work", [Mcp], false, [model], approved ? ["Gateway"] : []);

        Assert.Equal(expected, EnvironmentGuard.Violations(input).Count);
    }

    [Fact]
    public void Local_models_and_the_demo_instance_need_no_approval()
    {
        var fake = new OutboundModel("classifier", "fake", "fake", Local: true, Redacted: false);
        var remote = new OutboundModel("classifier", "gateway", "openai-compatible", Local: false, Redacted: false);

        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("work", [Mcp], false, [fake], [])));
        Assert.Empty(EnvironmentGuard.Violations(new GuardInput("demo", [Fixture], false, [remote], [])));
    }
}
