using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Tests;

/// <summary>The model catalog (ADR-0016 §5) and how the classifier's settings are built from it.</summary>
public sealed class ModelCatalogTests
{
    private static ModelCatalogOptions Catalog() => new()
    {
        Roles = { [ModelRoles.Classifier] = "fake-classifier-v1" },
        Endpoints =
        {
            ["fake"] = new() { Kind = "fake" },
            ["gateway"] = new() { Kind = "openai-compatible", BaseUrl = "https://gateway.example/v1", ApiKeyFile = "keys.json", ApiKeyField = "a.b" },
            ["local-onnx"] = new() { Kind = "onnx" },
        },
        Models =
        {
            ["fake-classifier-v1"] = new() { Endpoint = "fake", Capabilities = [ModelCapabilities.Chat] },
            ["text-model"] = new()
            {
                Endpoint = "gateway", Capabilities = [ModelCapabilities.Chat], ProviderModel = "vendor/text-model-27b",
                StructuredOutput = "native", Price = new() { Input = 1m, Output = 2m }, NeedsHumanBelow = 0.8,
                SecondOpinion = "check",
            },
            ["vision-model"] = new() { Endpoint = "gateway", Capabilities = [ModelCapabilities.Vision] },
            ["old-model"] = new() { Endpoint = "gateway", Capabilities = [ModelCapabilities.Chat], Enabled = false },
            ["orphan"] = new() { Endpoint = "nowhere", Capabilities = [ModelCapabilities.Chat] },
            ["embedder"] = new() { Endpoint = "local-onnx", Capabilities = [ModelCapabilities.Chat, ModelCapabilities.Embedding] },
        },
    };

    [Fact]
    public void The_classifier_role_defaults_to_the_fake_model_at_zero_cost()
    {
        var options = ClassifierModel.Options(Catalog());

        Assert.Equal("fake", options.Provider);
        Assert.Equal(FakeClassifierChatClient.ModelId, options.Model);
        Assert.Equal(0m, options.Prices[options.Model].Cost(1000, 1000, 0, 0));
    }

    [Fact]
    public void A_gateway_model_carries_its_endpoint_provider_name_output_mode_price_and_needs_human_settings()
    {
        var options = ClassifierModel.Options(Catalog(), "text-model");

        Assert.Equal("openai-compatible", options.Provider);
        Assert.Equal("vendor/text-model-27b", options.Model);
        Assert.Equal("gateway", options.EndpointName);
        Assert.Equal("https://gateway.example/v1", options.BaseUrl);
        Assert.Equal(("keys.json", "a.b"), (options.ApiKeyFile, options.ApiKeyField));
        Assert.Equal("native", options.StructuredOutput);
        Assert.Equal(3m, options.Prices["vendor/text-model-27b"].Cost(1_000_000, 1_000_000, 0, 0));
        Assert.Equal(0.8, options.NeedsHumanBelow);
        Assert.Equal(0.6, ClassifierModel.Options(Catalog()).NeedsHumanBelow);
        Assert.Equal("check", options.SecondOpinion);
        Assert.Equal("off", ClassifierModel.Options(Catalog()).SecondOpinion);
    }

    [Theory]
    [InlineData("vision-model", "cannot do 'chat'")]
    [InlineData("old-model", "disabled")]
    [InlineData("orphan", "endpoint 'nowhere'")]
    [InlineData("missing", "not in Ai:Models")]
    [InlineData("embedder", "cannot serve the classifier")]
    public void A_model_that_cannot_classify_fails_with_a_message_naming_ids_only(string model, string expected)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ClassifierModel.Options(Catalog(), model));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("gateway.example", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Roles_are_listed_per_model_and_a_gateway_without_a_url_is_not_configured()
    {
        var catalog = Catalog();

        Assert.Equal([ModelRoles.Classifier], ModelCatalog.RolesOf(catalog, "fake-classifier-v1"));
        Assert.Empty(ModelCatalog.RolesOf(catalog, "text-model"));
        Assert.False(ModelCatalog.IsConfigured(new AiEndpoint { Kind = "openai-compatible" }));
        Assert.True(ModelCatalog.IsConfigured(catalog.Endpoints["local-onnx"]));
    }
}
