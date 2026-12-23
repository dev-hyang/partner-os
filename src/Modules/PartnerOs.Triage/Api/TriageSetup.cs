using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Api;

/// <param name="From">The least confidence batch accept takes for this model; null = it takes none (ADR-0019 condition 4).</param>
internal sealed record BatchRuleView(string Model, double? From);

/// <param name="SecondOpinion"><c>off</c>, <c>resample</c> or <c>check</c> (ADR-0015 §7).</param>
internal sealed record TriageSetupView(
    string Model, string PromptVersion, string SecondOpinion, IReadOnlyList<BatchRuleView> BatchAccept, bool RedactionEnabled);

/// <summary>
/// What the Agents and Policy tabs show in S1, read-only (PRD S1 §5.6). Model names and rules only: no endpoint, address,
/// key file or redaction list.
/// </summary>
internal sealed class TriageSetup(ModelCatalogOptions catalog, ClassifierOptions classifier, BatchThresholds thresholds, RedactionOptions redaction)
{
    public TriageSetupView View()
    {
        var models = catalog.Models.Where(m => m.Value.Capabilities.Contains(ModelCapabilities.Chat))
            .Select(m => BatchThresholds.StoredName(catalog, m.Key, m.Value))
            .Append(classifier.Model)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal);
        return new TriageSetupView(
            classifier.Model, ClassifierPrompt.Version, classifier.SecondOpinion,
            models.Select(m => new BatchRuleView(m, thresholds.For(m))).ToList(), redaction.Enabled);
    }

    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/triage/setup", (TriageSetup setup) => Results.Ok(setup.View())).RequireCapability(Capabilities.ViewQueue);
}
