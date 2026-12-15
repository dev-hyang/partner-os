using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Eval.Tests;

/// <summary>
/// The committed model catalog (ADR-0016 §5): CI must never call a real model, and the repository must never hold
/// a gateway URL or key source. Loaded with an empty local file so a developer's own ai.json does not interfere.
/// </summary>
public sealed class CatalogDefaultsTests : IDisposable
{
    private readonly string _emptyLocal = Path.Combine(Path.GetTempPath(), $"partneros-ai-{Guid.NewGuid():N}.json");

    public CatalogDefaultsTests() => File.WriteAllText(_emptyLocal, "{}");

    public void Dispose() => File.Delete(_emptyLocal);

    private ModelCatalogOptions Committed() => AiSettings.Load(RepoRoot.Find(), _emptyLocal);

    [Fact]
    public void The_committed_classifier_and_embedding_are_the_fakes()
    {
        var resolved = ModelCatalog.Resolve(Committed(), ModelRoles.Classifier, ModelCapabilities.Chat);
        var embedding = ModelCatalog.Resolve(Committed(), ModelRoles.Embedding, ModelCapabilities.Embedding);

        Assert.Equal("fake", resolved.Endpoint.Kind);
        Assert.Equal("fake", embedding.Endpoint.Kind);
    }

    [Fact]
    public void Committed_endpoints_hold_no_url_or_key_source_and_every_model_has_a_known_endpoint()
    {
        var catalog = Committed();

        Assert.All(catalog.Endpoints.Values, e => Assert.True(e.BaseUrl is null && e.ApiKeyFile is null && e.ApiKeyField is null));
        Assert.All(catalog.Models.Values, m => Assert.Contains(m.Endpoint, catalog.Endpoints.Keys));
        Assert.All(catalog.Models.Values, m => Assert.NotEmpty(m.Capabilities));
    }

    [Fact]
    public void A_local_file_overrides_the_defaults()
    {
        File.WriteAllText(_emptyLocal, """{"Ai":{"Endpoints":{"gateway":{"BaseUrl":"https://gateway.example/v1"}},"Models":{"kokoro-82m":{"Enabled":false}}}}""");

        var catalog = Committed();

        Assert.Equal("https://gateway.example/v1", catalog.Endpoints["gateway"].BaseUrl);
        Assert.Equal("openai-compatible", catalog.Endpoints["gateway"].Kind);
        Assert.Equal("disabled", ModelsCommand.Status(catalog.Models["kokoro-82m"], catalog.Endpoints["gateway"]));
        Assert.Equal("ready", ModelsCommand.Status(catalog.Models["qwen3.8-27b"], catalog.Endpoints["gateway"]));
    }

    [Fact]
    public void The_models_command_and_its_probe_flag_parse()
    {
        var (options, error) = EvalOptions.Parse(["models", "--probe", "--settings", "x.json"]);

        Assert.Null(error);
        Assert.Equal(("models", true, "x.json"), (options!.Command, options.Probe, options.Settings));
        Assert.NotNull(EvalOptions.Parse(["s2"]).Error);
    }
}
