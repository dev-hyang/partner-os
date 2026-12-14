using System.Net;
using System.Text.Json;
using PartnerOs.Host.Environment;
using PartnerOs.Host.Health;

namespace PartnerOs.Host.Tests;

public sealed class HostStartupTests
{
    [Fact]
    public async Task Health_reports_the_instance_and_module_databases()
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("demo", body.RootElement.GetProperty("environment").GetString());
        Assert.Equal("ok", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("modules").GetArrayLength());
        Assert.Equal("demo", response.Headers.GetValues(HealthEndpoint.InstanceHeader).Single());
    }

    [Fact]
    public async Task Health_is_503_when_a_database_is_unreachable()
    {
        await using var factory = new HostFactory(Demo(), databasesUp: false);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Demo_with_a_real_source_refuses_to_start()
    {
        var settings = Demo();
        settings["Intake:Sources:1:Name"] = "mail";
        settings["Intake:Sources:1:Kind"] = "mcp";
        await using var factory = new HostFactory(settings);

        AssertRefused(Record.Exception(() => factory.CreateClient()));
    }

    [Fact]
    public async Task Work_that_finds_the_fixture_seed_refuses_to_start()
    {
        var settings = new Dictionary<string, string?> { [EnvironmentGuard.VariableName] = "work" };
        await using var factory = new HostFactory(settings, seedFound: true);

        AssertRefused(Record.Exception(() => factory.CreateClient()));
    }

    private static Dictionary<string, string?> Demo() => new()
    {
        [EnvironmentGuard.VariableName] = "demo",
        ["Intake:Sources:0:Name"] = "email",
        ["Intake:Sources:0:Kind"] = "fixture",
        ["Intake:Sources:0:Path"] = "email.json",
    };

    /// <summary>
    /// Program turns a guard failure into exit code 2, so under WebApplicationFactory the host just never
    /// serves. The exact exception is asserted in <see cref="EnvironmentGuardServiceTests"/>.
    /// </summary>
    private static void AssertRefused(Exception? exception) => Assert.NotNull(exception);
}
