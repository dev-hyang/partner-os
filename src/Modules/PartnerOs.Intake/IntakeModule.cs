using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Persistence;
using PartnerOs.Intake.Pipeline;
using PartnerOs.Intake.Reading;
using PartnerOs.Persistence;
using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Intake;

/// <summary>Entry point of the Intake module: the only public type besides its contracts.</summary>
public static class IntakeModule
{
    public const string Name = "intake";

    public static IServiceCollection AddIntakeModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IntakeDbContext>(Name, IntakeDbContext.Schema, npgsql => npgsql.UseVector());
        services.AddScoped<IIntakeSeedProbe, IntakeSeedProbe>();

        // Bound lazily: sources are built from the final configuration when first resolved.
        services.Configure<IntakeOptions>(configuration.GetSection(IntakeOptions.SectionName));
        services.AddSingleton<SignalSourceRegistry>();

        services.AddSingleton(p => new SignalFilter(p.GetRequiredService<IOptions<IntakeOptions>>().Value.SelfIdentities));
        services.AddSingleton(p => new SimilarityMatcher(p.GetRequiredService<IOptions<IntakeOptions>>().Value.Matching));

        services.AddSingleton(p => new MatchingRules(p.GetRequiredService<IOptions<IntakeOptions>>().Value.Matching.DuplicateThreshold));

        // The catalog's embedding role (ADR-0008, ADR-0016 §5), the deterministic fake by default and when no catalog
        // is configured; a provider registered earlier wins.
        services.TryAddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ =>
        {
            var catalog = new ModelCatalogOptions();
            configuration.GetSection(ModelCatalogOptions.Section).Bind(catalog);
            return catalog.Roles.ContainsKey(ModelRoles.Embedding) ? EmbeddingModel.Generator(catalog) : new HashingEmbeddingGenerator();
        });
        services.AddSingleton<SignalBatchProcessor>();
        services.AddScoped<ISourceScanner, SourceScanner>();
        services.AddScoped<ISignalReader, SignalReader>();

        return services;
    }
}
