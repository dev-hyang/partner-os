using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PartnerOs.Host.Environment;
using PartnerOs.Intake.Contracts;

namespace PartnerOs.Host.Tests;

/// <summary>The startup guard as the host runs it: configuration in, exception out.</summary>
public sealed class EnvironmentGuardServiceTests
{
    [Fact]
    public async Task Demo_with_a_real_source_throws_the_guard_exception()
    {
        var service = NewService(new()
        {
            [EnvironmentGuard.VariableName] = "demo",
            ["Intake:Sources:0:Name"] = "mail",
            ["Intake:Sources:0:Kind"] = "mcp",
        }, seedFound: false);

        var ex = await Assert.ThrowsAsync<EnvironmentGuardException>(() => service.StartAsync(TestContext.Current.CancellationToken));
        Assert.Contains("mail", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Work_probes_the_database_and_throws_when_the_seed_is_found()
    {
        var service = NewService(new() { [EnvironmentGuard.VariableName] = "work" }, seedFound: true);

        await Assert.ThrowsAsync<EnvironmentGuardException>(() => service.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Demo_with_fixtures_starts_and_records_the_instance()
    {
        var service = NewService(new()
        {
            [EnvironmentGuard.VariableName] = "demo",
            ["Intake:Sources:0:Name"] = "email",
            ["Intake:Sources:0:Kind"] = "fixture",
        }, seedFound: true);

        await service.StartAsync(TestContext.Current.CancellationToken);

        Assert.Equal(InstanceKind.Demo, service.Instance);
    }

    [Theory]
    [InlineData("work", true)]
    [InlineData("demo", false)]
    public async Task Only_work_checks_who_can_read_the_inbox(string instance, bool refused)
    {
        var service = NewService(new() { [EnvironmentGuard.VariableName] = instance }, seedFound: false, readableFolder: "/inbox/email");

        var error = await Record.ExceptionAsync(() => service.StartAsync(TestContext.Current.CancellationToken));

        Assert.Equal(refused, error is EnvironmentGuardException);
    }

    private static EnvironmentGuardService NewService(Dictionary<string, string?> settings, bool seedFound, string? readableFolder = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection()
            .AddScoped<IIntakeSeedProbe>(_ => new SeedProbe(seedFound))
            .AddSingleton<IInboxStatus>(new Inbox(readableFolder is null ? [] : [readableFolder]))
            .BuildServiceProvider();
        return new EnvironmentGuardService(
            configuration, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EnvironmentGuardService>.Instance);
    }

    private sealed class Inbox(IReadOnlyList<string> readable) : IInboxStatus
    {
        public IReadOnlyList<string> FoldersOthersCanRead() => readable;

        public IReadOnlyList<MissedExport> MissedExports() => [];
    }

    private sealed class SeedProbe(bool found) : IIntakeSeedProbe
    {
        public Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken) => Task.FromResult(found);

        public Task<bool> HasRealSignalsAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
