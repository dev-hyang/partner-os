using System.Text.Json;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Infrastructure;

/// <summary>
/// Finds the key for the openai-compatible provider without it ever being stored in this repository or logged:
/// either one field of a local JSON settings file the operator names (for example another local tool's settings,
/// so the key is not copied anywhere), or the <see cref="EnvironmentVariable"/>. Errors name the file and the field,
/// never a value.
/// </summary>
internal static class ApiKeySource
{
    public const string EnvironmentVariable = "PARTNEROS_LLM_API_KEY";

    public static string Resolve(ClassifierOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!string.IsNullOrWhiteSpace(options.ApiKeyFile))
        {
            return FromFile(Environment.ExpandEnvironmentVariables(options.ApiKeyFile), options.ApiKeyField);
        }

        return Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } key
            ? key
            : throw new InvalidOperationException(
                $"No key for endpoint '{options.EndpointName ?? "<endpoint>"}': set its ApiKeyFile and ApiKeyField in Ai:Endpoints, or {EnvironmentVariable}.");
    }

    /// <param name="field">A dotted path such as <c>settings.model.apiKey</c>.</param>
    public static string FromFile(string path, string? field)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            throw new InvalidOperationException("ApiKeyField is required with ApiKeyFile.");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var node = document.RootElement;
        foreach (var part in field.Split('.'))
        {
            if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part, out node))
            {
                throw new InvalidOperationException($"Field '{field}' not found in {Path.GetFileName(path)}.");
            }
        }

        return node.ValueKind == JsonValueKind.String && node.GetString() is { Length: > 0 } key
            ? key
            : throw new InvalidOperationException($"Field '{field}' in {Path.GetFileName(path)} is not a non-empty string.");
    }
}
