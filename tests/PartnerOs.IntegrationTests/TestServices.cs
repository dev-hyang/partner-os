using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using PartnerOs.Access;
using PartnerOs.Audit;
using PartnerOs.Intake;
using PartnerOs.Persistence;
using PartnerOs.Scheduling;
using PartnerOs.SharedKernel;
using PartnerOs.Triage;

namespace PartnerOs.IntegrationTests;

/// <summary>Builds the modules' real registrations against the test database.</summary>
internal static class TestServices
{
    public static ServiceProvider Build(string connectionString, Action<IServiceCollection>? configure = null) =>
        Build(connectionString, settings: null, configure);

    /// <summary>As <see cref="Build(string, Action{IServiceCollection}?)"/>, plus the four fixture sources, no-delay retries
    /// and the given extra settings.</summary>
    public static ServiceProvider BuildWithSources(
        string connectionString, Action<IServiceCollection>? configure = null, Dictionary<string, string?>? settings = null)
    {
        var all = new Dictionary<string, string?>
        {
            ["Intake:FixtureBasePath"] = RepoPaths.Sources,
            ["Intake:SelfIdentities:0"] = "jordan.lee",
            ["Scheduling:RetryBaseDelay"] = "00:00:00",
        };
        string[] sources = ["email", "chat", "tracker", "mr"];
        for (var i = 0; i < sources.Length; i++)
        {
            all[$"Intake:Sources:{i}:Name"] = sources[i];
            all[$"Intake:Sources:{i}:Kind"] = "fixture";
            all[$"Intake:Sources:{i}:Path"] = $"{sources[i]}.json";
        }

        foreach (var (key, value) in settings ?? [])
        {
            all[key] = value;
        }

        return Build(connectionString, all, configure);
    }

    private static ServiceProvider Build(
        string connectionString, Dictionary<string, string?>? settings, Action<IServiceCollection>? configure)
    {
        var db = new NpgsqlConnectionStringBuilder(connectionString);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Host"] = db.Host,
            ["Database:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Database"] = db.Database,
            ["Database:Username"] = db.Username,
            ["Database:Password"] = db.Password,
        }).AddInMemoryCollection(settings ?? []).Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment())
            .AddPartnerOsPersistence(configuration)
            .AddIntakeModule(configuration)
            .AddTriageModule(configuration)
            .AddSchedulingModule(configuration)
            .AddAccessModule(configuration)
            .AddAuditModule();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}

/// <summary>Fixture paths are absolute in tests, so the content root only has to exist.</summary>
internal sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Test";

    public string ApplicationName { get; set; } = "PartnerOs.IntegrationTests";

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
