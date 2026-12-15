namespace PartnerOs.SharedKernel.Ai;

/// <summary>A catalog model with its endpoint, ready for an adapter to build a client from.</summary>
public sealed record ResolvedModel(string Id, AiModel Model, string EndpointName, AiEndpoint Endpoint)
{
    /// <summary>The name to send to the endpoint.</summary>
    public string ProviderModel => string.IsNullOrWhiteSpace(Model.ProviderModel) ? Id : Model.ProviderModel;
}

/// <summary>Looks up models in <see cref="ModelCatalogOptions"/>. Errors name catalog ids only, never a URL or key.</summary>
public static class ModelCatalog
{
    /// <param name="modelId">An explicit catalog id; when null, the model assigned to <paramref name="role"/>.</param>
    public static ResolvedModel Resolve(ModelCatalogOptions catalog, string role, string capability, string? modelId = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var id = modelId ?? (catalog.Roles.TryGetValue(role, out var assigned) ? assigned : null)
            ?? throw new InvalidOperationException($"No model for role '{role}': set Ai:Roles:{role}.");
        var model = catalog.Models.TryGetValue(id, out var found) ? found
            : throw new InvalidOperationException($"Model '{id}' is not in Ai:Models.");
        if (!model.Enabled)
        {
            throw new InvalidOperationException($"Model '{id}' is disabled in Ai:Models.");
        }

        if (!model.Capabilities.Contains(capability, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Model '{id}' cannot do '{capability}' (it lists: {string.Join(", ", model.Capabilities)}).");
        }

        var endpoint = catalog.Endpoints.TryGetValue(model.Endpoint, out var e) ? e
            : throw new InvalidOperationException($"Model '{id}' names endpoint '{model.Endpoint}', which is not in Ai:Endpoints.");
        return new ResolvedModel(id, model, model.Endpoint, endpoint);
    }

    /// <summary>The roles each model is assigned to, for listings.</summary>
    public static IReadOnlyList<string> RolesOf(ModelCatalogOptions catalog, string modelId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return [.. catalog.Roles.Where(r => string.Equals(r.Value, modelId, StringComparison.OrdinalIgnoreCase)).Select(r => r.Key).Order(StringComparer.Ordinal)];
    }

    /// <summary>Whether the endpoint has what it needs to be called (a gateway needs a base URL).</summary>
    public static bool IsConfigured(AiEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return endpoint.Kind != "openai-compatible" || !string.IsNullOrWhiteSpace(endpoint.BaseUrl);
    }
}
