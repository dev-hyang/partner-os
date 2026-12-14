using PartnerOs.Host.Environment;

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
}
