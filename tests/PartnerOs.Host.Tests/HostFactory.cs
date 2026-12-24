using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PartnerOs.Host.Startup;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Host.Tests;

/// <summary>Hosts the real Program with in-memory config and fake databases (no Postgres needed).</summary>
internal sealed class HostFactory(Dictionary<string, string?> settings, bool databasesUp = true, bool seedFound = false,
    string aiSettings = LocalAiSettings.None)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "none" by default: a developer's own ai.json must not change what the tests see.
        builder.UseSetting(LocalAiSettings.VariableName, aiSettings);

        // The scheduler loop needs a database; these tests run without one.
        builder.ConfigureAppConfiguration(config => config
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:Enabled"] = "false" })
            .AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IModuleDatabase>();
            services.RemoveAll<IOutboxStore>();
            services.RemoveAll<IIntakeSeedProbe>();
            services.AddSingleton<IModuleDatabase>(new FakeDatabase("intake", databasesUp));
            services.AddSingleton<IModuleDatabase>(new FakeDatabase("audit", databasesUp));
            services.AddSingleton<IIntakeSeedProbe>(new FakeSeedProbe(seedFound));
        });
    }

    private sealed class FakeDatabase(string module, bool up) : IModuleDatabase
    {
        public string ModuleName => module;

        public string Schema => module;

        public Task MigrateAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken) => Task.FromResult(up);

        public Task ClearAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeSeedProbe(bool found) : IIntakeSeedProbe
    {
        public Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken) => Task.FromResult(found);

        public Task<bool> HasRealSignalsAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
