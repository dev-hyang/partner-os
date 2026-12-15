using Microsoft.Extensions.AI;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// A local sentence-embedding model run in process with ONNX Runtime on the CPU (ADR-0008 §4): XLM-R tokens in,
/// the encoder's last hidden state out, mean-pooled over the real tokens and L2-normalized, as both candidate models
/// are trained to be used. Nothing leaves the machine. The model folder holds <c>model.onnx</c> and
/// <c>sentencepiece.bpe.model</c>.
/// </summary>
internal sealed class OnnxEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public const int MaxTokens = 512;
    private const int BatchSize = 16;

    private readonly InferenceSession _session;
    private readonly XlmRobertaTokenizer _tokenizer;
    private readonly string _modelId;
    private readonly string _prefix;
    private readonly string _output;
    private readonly bool _needsTypeIds;
    private readonly EmbeddingGeneratorMetadata _info;

    private OnnxEmbeddingGenerator(InferenceSession session, XlmRobertaTokenizer tokenizer, string modelId, string? prefix)
    {
        _session = session;
        _tokenizer = tokenizer;
        _modelId = modelId;
        _prefix = prefix ?? "";
        _needsTypeIds = session.InputMetadata.ContainsKey("token_type_ids");
        _output = session.OutputMetadata.Keys.FirstOrDefault(k => k is "last_hidden_state" or "token_embeddings")
            ?? throw new InvalidOperationException($"Model '{modelId}' has no last_hidden_state or token_embeddings output.");
        _info = new EmbeddingGeneratorMetadata("onnx", defaultModelId: modelId, defaultModelDimensions: (int)session.OutputMetadata[_output].Dimensions[^1]);
    }

    /// <param name="prefix">Put before every input, for example "query: " for the e5 family.</param>
    public static OnnxEmbeddingGenerator Load(string folder, string modelId, string? prefix)
    {
        using var spm = File.OpenRead(Path.Combine(folder, "sentencepiece.bpe.model"));
        var tokenizer = new XlmRobertaTokenizer(spm);
        using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        return new OnnxEmbeddingGenerator(new InferenceSession(Path.Combine(folder, "model.onnx"), options), tokenizer, modelId, prefix);
    }

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var batch in values.Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.AddRange(Embed(batch).Select(v => new Embedding<float>(v) { ModelId = _modelId }));
        }

        return Task.FromResult(result);
    }

    private List<float[]> Embed(string[] texts)
    {
        var tokens = texts.Select(t => _tokenizer.Encode(_prefix + t, MaxTokens)).ToList();
        var length = tokens.Max(t => t.Length);
        var ids = new DenseTensor<long>([tokens.Count, length]);
        var mask = new DenseTensor<long>([tokens.Count, length]);
        for (var row = 0; row < tokens.Count; row++)
        {
            for (var col = 0; col < length; col++)
            {
                var real = col < tokens[row].Length;
                ids[row, col] = real ? tokens[row][col] : XlmRobertaTokenizer.Pad;
                mask[row, col] = real ? 1 : 0;
            }
        }

        var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("input_ids", ids), NamedOnnxValue.CreateFromTensor("attention_mask", mask) };
        if (_needsTypeIds)
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>([tokens.Count, length])));
        }

        using var outputs = _session.Run(inputs, [_output]);
        var hidden = outputs[0].AsTensor<float>();
        return [.. Enumerable.Range(0, tokens.Count).Select(row => MeanPool(hidden, row, tokens[row].Length))];
    }

    /// <summary>The mean of the first <paramref name="realTokens"/> token vectors of one row, L2-normalized.</summary>
    internal static float[] MeanPool(Tensor<float> hidden, int row, int realTokens)
    {
        var size = hidden.Dimensions[^1];
        var vector = new float[size];
        for (var token = 0; token < realTokens; token++)
        {
            for (var i = 0; i < size; i++)
            {
                vector[i] += hidden[row, token, i];
            }
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        for (var i = 0; i < size && norm > 0; i++)
        {
            vector[i] /= norm;
        }

        return vector;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType == typeof(EmbeddingGeneratorMetadata) ? _info : null;

    public void Dispose() => _session.Dispose();
}
