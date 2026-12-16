using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PartnerOs.Persistence;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Persistence;
using PartnerOs.Triage.Pipeline;

namespace PartnerOs.Triage;

/// <summary>Entry point of the Triage module: the only public type of the module assembly.</summary>
public static class TriageModule
{
    public const string Name = "triage";

    public static IServiceCollection AddTriageModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<TriageDbContext>(Name, TriageDbContext.Schema);
        services.Configure<TriageOptions>(configuration.GetSection(TriageOptions.SectionName));

        // The catalog's classifier role (ADR-0016 §5); the fake when no catalog is configured. Built on first use, so a
        // provider's key file is read only when a scan classifies (ADR-0015 §8).
        services.AddSingleton(_ =>
        {
            var catalog = new ModelCatalogOptions();
            configuration.GetSection(ModelCatalogOptions.Section).Bind(catalog);
            var options = catalog.Roles.ContainsKey(ModelRoles.Classifier) ? ClassifierModel.Options(catalog) : new ClassifierOptions();

            // The model's measured threshold comes from the catalog; the workspace setting overrides it (PRD US-2, §5.6).
            options.NeedsHumanBelow = configuration.GetValue($"{ClassifierOptions.Section}:NeedsHumanBelow", options.NeedsHumanBelow);
            options.InsufficientInfoMinWords = configuration.GetValue($"{ClassifierOptions.Section}:InsufficientInfoMinWords", options.InsufficientInfoMinWords);
            return options;
        });
        services.AddSingleton(p =>
        {
            var settings = p.GetRequiredService<ClassifierOptions>();
            var services = LoadCatalog(p.GetRequiredService<IOptions<TriageOptions>>().Value, p.GetRequiredService<IHostEnvironment>());
            return new SignalClassifier(
                ClassifierModel.Client(settings), new ClassifierPrompt(services), new ClassificationValidator(services), settings);
        });
        services.AddScoped<ITriageLock, PostgresTriageLock>();
        services.AddScoped<ISignalTriage, SignalTriage>();
        return services;
    }

    private static IReadOnlyList<CatalogService> LoadCatalog(TriageOptions options, IHostEnvironment host) =>
        string.IsNullOrWhiteSpace(options.CatalogPath)
            ? []
            : ServiceCatalog.Load(Path.GetFullPath(Path.Combine(host.ContentRootPath, options.CatalogPath)));
}
