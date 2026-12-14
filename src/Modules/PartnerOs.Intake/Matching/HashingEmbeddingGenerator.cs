using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// A deterministic stand-in embedding (feature hashing of word unigrams and bigrams). It runs until the ADR-0008
/// model is installed, and stays the generator for tests and CI: it needs no download, no network and no key, so
/// every run gives the same numbers. It sees lexical overlap only, so it misses paraphrases and cross-language
/// duplicates by design: eval results with it are a floor, not a measure of the real matcher.
/// </summary>
internal sealed class HashingEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public const string ModelId = "fake-hashing-v1";
    /// <summary>The same size as the ADR-0008 candidate models, so the fake fits the same column.</summary>
    public const int Dimensions = 384;

    private static readonly EmbeddingGeneratorMetadata Info = new("fake", defaultModelId: ModelId, defaultModelDimensions: Dimensions);

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        var embeddings = values.Select(v => new Embedding<float>(Embed(v)) { ModelId = ModelId });
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType == typeof(EmbeddingGeneratorMetadata) ? Info : null;

    public void Dispose()
    {
    }

    internal static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        var tokens = Tokenize(text);
        for (var i = 0; i < tokens.Count; i++)
        {
            Add(vector, tokens[i]);
            if (i + 1 < tokens.Count)
            {
                Add(vector, tokens[i] + " " + tokens[i + 1]);
            }
        }

        Normalize(vector);
        return vector;
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in text.ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
                continue;
            }

            Flush(current, tokens);
        }

        Flush(current, tokens);
        return tokens;
    }

    private static void Flush(StringBuilder current, List<string> tokens)
    {
        if (current.Length > 1)
        {
            tokens.Add(current.ToString());
        }

        current.Clear();
    }

    private static void Add(float[] vector, string feature)
    {
        var hash = Fnv1a(Encoding.UTF8.GetBytes(feature));
        var index = (int)(hash % Dimensions);
        vector[index] += (hash & 0x8000_0000) == 0 ? 1f : -1f;
    }

    /// <summary>FNV-1a, 32 bit: stable across processes and platforms, unlike string.GetHashCode.</summary>
    private static uint Fnv1a(byte[] bytes)
    {
        var hash = 2166136261u;
        foreach (var b in bytes)
        {
            hash = unchecked((hash ^ b) * 16777619u);
        }

        return hash;
    }

    private static void Normalize(float[] vector)
    {
        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm == 0)
        {
            return;
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }
    }
}
