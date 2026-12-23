using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Api;

/// <param name="From">The least confidence batch accept takes for this model; null = it takes none (ADR-0019 condition 4).</param>
internal sealed record BatchRuleView(string Model, double? From);

/// <param name="NeedsHumanBelow">Confidence under which a candidate goes to a person; measured per model (CR-008).</param>
/// <param name="DuplicateFrom">Similarity from which two signals are proposed as duplicates.</param>
internal sealed record ClassificationView(
    IReadOnlyList<string> Types, IReadOnlyList<string> Urgencies, double NeedsHumanBelow, double DuplicateFrom);

/// <param name="SecondOpinion"><c>off</c>, <c>resample</c> or <c>check</c> (ADR-0015 §7).</param>
internal sealed record TriageSetupView(
    string Model, string PromptVersion, string SecondOpinion, IReadOnlyList<BatchRuleView> BatchAccept, bool RedactionEnabled,
    ClassificationView Classification);

/// <summary>
/// What the Agents, Policy, Classification and Catalog tabs show in S1, read-only (PRD S1 §5.6). Model names and rules only: no endpoint, address,
/// key file or redaction list.
/// </summary>
internal sealed class TriageSetup(
    ModelCatalogOptions catalog, ClassifierOptions classifier, BatchThresholds thresholds, RedactionOptions redaction, MatchingRules matching)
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
            models.Select(m => new BatchRuleView(m, thresholds.For(m))).ToList(), redaction.Enabled,
            new ClassificationView(Labels<SignalType>(), Labels<Urgency>(), classifier.NeedsHumanBelow, matching.DuplicateFrom));
    }

    public static void Map(IEndpointRouteBuilder api)
    {
        var read = api.MapGroup("/triage").RequireCapability(Capabilities.ViewQueue);
        read.MapGet("/setup", (TriageSetup setup) => Results.Ok(setup.View()));
        read.MapGet("/catalog", (IReadOnlyList<CatalogService> services) => Results.Ok(new { services }));
    }

    private static List<string> Labels<TEnum>()
        where TEnum : struct, Enum => Enum.GetNames<TEnum>().Select(JsonNamingPolicy.SnakeCaseLower.ConvertName).ToList();
}
