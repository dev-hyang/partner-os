using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
    public static ServiceProvider Build(string connectionString, Action<IServiceCollection>? configure = null)
    {
        var db = new NpgsqlConnectionStringBuilder(connectionString);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Host"] = db.Host,
            ["Database:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Database"] = db.Database,
            ["Database:Username"] = db.Username,
            ["Database:Password"] = db.Password,
        }).Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IClock, SystemClock>()
            .AddPartnerOsPersistence(configuration)
            .AddIntakeModule(configuration)
            .AddTriageModule()
            .AddSchedulingModule()
            .AddAccessModule()
            .AddAuditModule();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
