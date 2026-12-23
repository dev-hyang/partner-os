using System.Text.Json;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Tests;

/// <summary>The read-only Agents and Policy tabs (PRD S1 §5.6) show models and rules, never where or how they are reached.</summary>
public sealed class TriageSetupTests
{
    [Fact]
    public void It_shows_the_model_and_its_rules_but_no_endpoint_key_file_or_redaction_list()
    {
        var catalog = new ModelCatalogOptions();
        catalog.Roles[ModelRoles.Classifier] = "small";
        catalog.Endpoints["hidden-endpoint"] = new AiEndpoint
        {
            Kind = "openai-compatible", BaseUrl = "https://hidden-host.example/v1", ApiKeyFile = "hidden-file.json", ApiKeyField = "hidden.field",
        };
        catalog.Models["small"] = new AiModel { Endpoint = "hidden-endpoint", Capabilities = [ModelCapabilities.Chat], SecondOpinion = "check", NeedsHumanBelow = 0.7 };
        catalog.Models["measured"] = new AiModel { Endpoint = "hidden-endpoint", Capabilities = [ModelCapabilities.Chat], BatchAcceptFrom = 0.9 };
        catalog.Models["vectors"] = new AiModel { Endpoint = "hidden-endpoint", Capabilities = [ModelCapabilities.Embedding] };
        var redaction = new RedactionOptions();
        redaction.Lists.People.Add(new NamedEntry { Name = "Hidden Person" });

        var view = new TriageSetup(catalog, ClassifierModel.Options(catalog), BatchThresholds.From(catalog), redaction, new MatchingRules(0.6)).View();

        Assert.Equal(("small", "check", true), (view.Model, view.SecondOpinion, view.RedactionEnabled));
        Assert.Equal([new BatchRuleView("measured", 0.9), new BatchRuleView("small", null)], view.BatchAccept);
        Assert.Equal((0.7, 0.6), (view.Classification.NeedsHumanBelow, view.Classification.DuplicateFrom));
        Assert.Equal(["feature", "bug", "question", "incident", "chore", "noise"], view.Classification.Types);
        Assert.Equal(["none", "low", "normal", "high", "critical"], view.Classification.Urgencies);
        Assert.DoesNotContain("hidden", JsonSerializer.Serialize(view), StringComparison.OrdinalIgnoreCase);
    }
}
