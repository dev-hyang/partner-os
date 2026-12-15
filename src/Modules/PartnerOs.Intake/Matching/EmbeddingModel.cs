using Microsoft.Extensions.AI;
using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Intake.Matching;

/// <summary>Builds the embedder from the model catalog's <c>embedding</c> role (ADR-0008 §4, ADR-0016 §5).</summary>
internal static class EmbeddingModel
{
    /// <param name="modelId">A catalog id that overrides the role's model, for example from an eval flag.</param>
    public static IEmbeddingGenerator<string, Embedding<float>> Generator(ModelCatalogOptions catalog, string? modelId = null)
    {
        var resolved = ModelCatalog.Resolve(catalog, ModelRoles.Embedding, ModelCapabilities.Embedding, modelId);
        return resolved.Endpoint.Kind switch
        {
            "fake" => new HashingEmbeddingGenerator(),
            "onnx" => OnnxEmbeddingGenerator.Load(Folder(resolved), resolved.Id, resolved.Model.InputPrefix),
            _ => throw new InvalidOperationException(
                $"Endpoint '{resolved.EndpointName}' is of kind '{resolved.Endpoint.Kind}', which cannot serve embeddings."),
        };
    }

    private static string Folder(ResolvedModel resolved)
    {
        var root = resolved.Endpoint.Folder
            ?? throw new InvalidOperationException($"Endpoint '{resolved.EndpointName}' needs a Folder in Ai:Endpoints.");
        var folder = Path.Combine(Environment.ExpandEnvironmentVariables(root), resolved.ProviderModel);
        return File.Exists(Path.Combine(folder, "model.onnx"))
            ? folder
            : throw new InvalidOperationException($"Model '{resolved.Id}' has no model.onnx in its folder {folder} (ADR-0008: download it first).");
    }
}
