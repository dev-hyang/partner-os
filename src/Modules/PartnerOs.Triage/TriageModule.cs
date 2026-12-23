using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PartnerOs.Audit.Contracts;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Persistence;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Persistence;
using PartnerOs.Triage.Pipeline;
using PartnerOs.Triage.Redaction;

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
            options.SecondOpinion = configuration.GetValue($"{ClassifierOptions.Section}:SecondOpinion", options.SecondOpinion)!;
            return options;
        });
        AddRedaction(services, configuration);
        services.AddSingleton(p => LoadCatalog(p.GetRequiredService<IOptions<TriageOptions>>().Value, p.GetRequiredService<IHostEnvironment>()));
        services.AddSingleton(p =>
        {
            var settings = p.GetRequiredService<ClassifierOptions>();
            var services = p.GetRequiredService<IReadOnlyList<CatalogService>>();
            var client = ClassifierModel.Client(settings);
            var redaction = p.GetRequiredService<RedactionOptions>();

            // ADR-0018 §1: when on, every chat client is wrapped, the in-process fake included, so the eval and CI
            // measure the same path a real endpoint takes. The work instance refuses to start with it off.
            if (redaction.Enabled)
            {
                client = new RedactingChatClient(client, p.GetRequiredService<OutboundRedactor>(), settings.EndpointName ?? settings.Provider);
            }

            return new SignalClassifier(client, new ClassifierPrompt(services), new ClassificationValidator(services), settings);
        });
        services.AddSingleton<IOutboundModels, OutboundModels>();
        services.AddScoped<ITriageLock, PostgresTriageLock>();
        services.AddScoped<ISignalTriage, SignalTriage>();
        services.AddScoped<QueueReader>();
        services.AddScoped<CandidateActions>();
        services.AddScoped<CorrectionLog>();
        services.AddScoped<BatchAccept>();
        services.AddDataProtection();
        services.AddSingleton(_ =>
        {
            var catalog = new ModelCatalogOptions();
            configuration.GetSection(ModelCatalogOptions.Section).Bind(catalog);
            return BatchThresholds.From(catalog);
        });
        services.AddSingleton(p =>
        {
            var catalog = new ModelCatalogOptions();
            configuration.GetSection(ModelCatalogOptions.Section).Bind(catalog);
            return new TriageSetup(
                catalog, p.GetRequiredService<ClassifierOptions>(), p.GetRequiredService<BatchThresholds>(), p.GetRequiredService<RedactionOptions>(),
                p.GetRequiredService<MatchingRules>());
        });
        services.AddScoped<ICorrectionSource, CorrectionSource>();
        services.AddIntegrationEvent<AuditRequested>(AuditRequested.EventName);
        return services;
    }

    /// <summary>Maps the review queue's endpoints on the API group (ADR-0019 §1).</summary>
    public static IEndpointRouteBuilder MapTriageEndpoints(this IEndpointRouteBuilder api)
    {
        TriageEndpoints.Map(api);
        TriageSetup.Map(api);
        ActionEndpoints.Map(api);
        ActionEndpoints.MapBatch(api);
        return api;
    }

    private static void AddRedaction(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ =>
        {
            var options = new RedactionOptions();
            configuration.GetSection(RedactionOptions.Section).Bind(options);
            return options;
        });
        services.AddSingleton<IRedactionMapStore, DatabaseRedactionMapStore>();
        services.AddSingleton<OutboundRedactor>();
    }

    private static IReadOnlyList<CatalogService> LoadCatalog(TriageOptions options, IHostEnvironment host) =>
        string.IsNullOrWhiteSpace(options.CatalogPath)
            ? []
            : ServiceCatalog.Load(Path.GetFullPath(Path.Combine(host.ContentRootPath, options.CatalogPath)));
}
