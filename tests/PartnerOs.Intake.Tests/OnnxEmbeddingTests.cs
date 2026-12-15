using Microsoft.Extensions.AI;
using Microsoft.ML.OnnxRuntime.Tensors;
using PartnerOs.Intake.Matching;
using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Intake.Tests;

/// <summary>
/// The local embedding model (ADR-0008 §4). Tests that need the downloaded weights skip when they are absent,
/// as on CI, which downloads nothing; pooling and the catalog wiring run everywhere.
/// </summary>
public sealed class OnnxEmbeddingTests
{
    private static readonly string Models = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".partner-os", "models");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Mean_pooling_uses_only_the_real_tokens_and_normalizes()
    {
        var hidden = new DenseTensor<float>(new float[] { 3, 0, 0, 4, 100, 100 }, [1, 3, 2]);

        var vector = OnnxEmbeddingGenerator.MeanPool(hidden, 0, realTokens: 2);

        Assert.Equal(0.6f, vector[0], 4);
        Assert.Equal(0.8f, vector[1], 4);
    }

    [Fact]
    public void The_catalog_builds_the_fake_by_default_and_names_a_missing_model_folder()
    {
        var catalog = new ModelCatalogOptions
        {
            Roles = { [ModelRoles.Embedding] = "fake-hashing-v1" },
            Endpoints = { ["fake"] = new() { Kind = "fake" }, ["local-onnx"] = new() { Kind = "onnx", Folder = Path.GetTempPath() } },
            Models =
            {
                ["fake-hashing-v1"] = new() { Endpoint = "fake", Capabilities = [ModelCapabilities.Embedding] },
                ["not-downloaded"] = new() { Endpoint = "local-onnx", Capabilities = [ModelCapabilities.Embedding] },
            },
        };

        using var fake = EmbeddingModel.Generator(catalog);
        var error = Assert.Throws<InvalidOperationException>(() => EmbeddingModel.Generator(catalog, "not-downloaded"));

        Assert.IsType<HashingEmbeddingGenerator>(fake);
        Assert.Contains("'not-downloaded' has no model.onnx", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_tokenizer_matches_the_xlm_roberta_ids()
    {
        var spm = Path.Combine(Models, "multilingual-e5-small", "sentencepiece.bpe.model");
        Assert.SkipUnless(File.Exists(spm), "ADR-0008 model not downloaded");
        using var stream = File.OpenRead(spm);

        var ids = new XlmRobertaTokenizer(stream).Encode("Hello world", OnnxEmbeddingGenerator.MaxTokens);

        Assert.Equal([0L, 35378, 8999, 2], ids);
    }

    [Theory]
    [InlineData("multilingual-e5-small", "query: ")]
    [InlineData("paraphrase-multilingual-MiniLM-L12-v2", null)]
    public async Task Paraphrases_and_translations_score_above_unrelated_text(string model, string? prefix)
    {
        var folder = Path.Combine(Models, model);
        Assert.SkipUnless(File.Exists(Path.Combine(folder, "model.onnx")), "ADR-0008 model not downloaded");
        using var embedder = OnnxEmbeddingGenerator.Load(folder, model, prefix);

        var vectors = await embedder.GenerateAsync(
            [
                "The nightly export job failed again, can you take a look?",
                "Could you check why the overnight export broke once more?",
                "夜间导出任务又失败了，你能看一下吗？",
                "Lunch menu for Friday: pasta and salad.",
            ],
            cancellationToken: Ct);
        var v = vectors.Select(e => e.Vector.ToArray()).ToList();

        Assert.Equal(384, v[0].Length);
        Assert.Equal(model, embedder.GetService<EmbeddingGeneratorMetadata>()?.DefaultModelId);
        var (paraphrase, translation, unrelated) = (Cosine(v[0], v[1]), Cosine(v[0], v[2]), Cosine(v[0], v[3]));
        var scores = $"paraphrase {paraphrase:0.000}, translation {translation:0.000}, unrelated {unrelated:0.000}";
        Assert.True(paraphrase > unrelated + 0.05 && translation > unrelated + 0.05, scores);
    }

    private static double Cosine(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum();
}
