using PartnerOs.Host.Startup;

namespace PartnerOs.Host.Tests;

/// <summary>The demo reset empties a database, so it refuses anything but the named demo database (ADR-0011).</summary>
public sealed class DemoResetCommandTests
{
    private const string Demo = "partneros_demo";

    [Fact]
    public void It_runs_only_on_a_demo_instance_with_its_own_database_named() =>
        Assert.Null(DemoResetCommand.Problem("demo", Demo, ["--database", Demo]));

    [Theory]
    [InlineData("work", Demo, "only a demo instance")]
    [InlineData(null, Demo, "only a demo instance")]
    [InlineData("demo", "partneros_work", "configured for 'partneros_demo'")]
    [InlineData("demo", "PARTNEROS_DEMO", "configured for 'partneros_demo'")]
    public void It_refuses_another_instance_or_database(string? environment, string typed, string expected) =>
        Assert.Contains(expected, DemoResetCommand.Problem(environment, Demo, ["--database", typed]), StringComparison.Ordinal);

    [Fact]
    public void It_refuses_without_the_database_name()
    {
        Assert.Contains("name the database", DemoResetCommand.Problem("demo", Demo, []), StringComparison.Ordinal);
        Assert.Contains("name the database", DemoResetCommand.Problem("demo", Demo, ["--yes", Demo]), StringComparison.Ordinal);
    }
}
