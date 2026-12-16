using Microsoft.Extensions.AI;
using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Infrastructure;

namespace PartnerOs.Triage.Classification;

/// <summary>Builds the classifier from the model catalog's <c>classifier</c> role (ADR-0016 §5).</summary>
internal static class ClassifierModel
{
    private static readonly string[] Kinds = ["fake", "claude", "openai-compatible"];

    /// <param name="modelId">A catalog id that overrides the role's model, for example from an eval flag.</param>
    /// <param name="effort">Overrides the model's effort (Claude only).</param>
    public static ClassifierOptions Options(ModelCatalogOptions catalog, string? modelId = null, string? effort = null)
    {
        var resolved = ModelCatalog.Resolve(catalog, ModelRoles.Classifier, ModelCapabilities.Chat, modelId);
        var endpoint = resolved.Endpoint;
        if (!Kinds.Contains(endpoint.Kind, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Endpoint '{resolved.EndpointName}' is of kind '{endpoint.Kind}', which cannot serve the classifier.");
        }

        var options = new ClassifierOptions
        {
            Provider = endpoint.Kind,
            Model = endpoint.Kind == "fake" ? FakeClassifierChatClient.ModelId : resolved.ProviderModel,
            EndpointName = resolved.EndpointName,
            BaseUrl = endpoint.BaseUrl,
            ApiKeyFile = endpoint.ApiKeyFile,
            ApiKeyField = endpoint.ApiKeyField,
            StructuredOutput = resolved.Model.StructuredOutput,
            Temperature = resolved.Model.Temperature,
        };
        options.Effort = effort ?? resolved.Model.Effort ?? options.Effort;
        options.NeedsHumanBelow = resolved.Model.NeedsHumanBelow ?? options.NeedsHumanBelow;
        options.SecondOpinion = resolved.Model.SecondOpinion ?? options.SecondOpinion;
        if (endpoint.Kind == "fake")
        {
            options.Prices[options.Model] = new ModelPrice();
        }
        else if (resolved.Model.Price is { } price)
        {
            options.Prices[options.Model] = price;
        }

        return options;
    }

    public static IChatClient Client(ClassifierOptions options) => options.Provider switch
    {
        "claude" => ClaudeChatClient.Create(options),
        "openai-compatible" => OpenAiCompatibleChatClient.Create(options),
        _ => new FakeClassifierChatClient(),
    };
}
