using System.Collections.Concurrent;
using System.Text.Json;

namespace PartnerOs.Intake.Inbox;

/// <summary>
/// Checks an inbox file against its source's published schema (<c>docs/inbox/schemas</c>, embedded in this assembly).
/// It reads the JSON Schema keywords those files use and refuses to load a schema with any other, so the published
/// contract and the code cannot drift apart.
/// </summary>
internal sealed class InboxSchema
{
    private static readonly ConcurrentDictionary<string, InboxSchema> Loaded = new(StringComparer.Ordinal);

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "$schema", "title", "description", "type", "const", "required", "properties", "additionalProperties",
        "items", "minLength", "maxLength", "minimum", "maximum", "format",
    };

    private readonly JsonElement root;

    private InboxSchema(JsonElement root)
    {
        EnsureKnown(root);
        this.root = root;
    }

    /// <exception cref="InvalidOperationException">No schema is published for the source.</exception>
    public static InboxSchema For(string source) => Loaded.GetOrAdd(source, Load);

    /// <returns>The first problem as "path: what is wrong", or null when the item is valid.</returns>
    public string? FindProblem(JsonElement item) => Check(item, root, "$");

    private static InboxSchema Load(string source)
    {
        using var stream = typeof(InboxSchema).Assembly.GetManifestResourceStream($"inbox.{source}.schema.json")
            ?? throw new InvalidOperationException($"Source '{source}' has no inbox schema; a drop-folder source is email, chat, tracker or mr.");
        using var document = JsonDocument.Parse(stream);
        return new InboxSchema(document.RootElement.Clone());
    }

    private static void EnsureKnown(JsonElement schema)
    {
        var unknown = schema.EnumerateObject().FirstOrDefault(p => !Keywords.Contains(p.Name));
        if (unknown.Value.ValueKind != JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"The inbox schema uses '{unknown.Name}', which the validator does not support.");
        }

        if (schema.TryGetProperty("properties", out var properties))
        {
            foreach (var property in properties.EnumerateObject())
            {
                EnsureKnown(property.Value);
            }
        }

        if (schema.TryGetProperty("items", out var items))
        {
            EnsureKnown(items);
        }
    }

    private static string? Check(JsonElement value, JsonElement schema, string path) => schema.GetProperty("type").GetString() switch
    {
        "object" => CheckObject(value, schema, path),
        "array" => CheckArray(value, schema, path),
        "string" => InboxValues.CheckString(value, schema, path),
        "integer" => InboxValues.CheckInteger(value, schema, path),
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : $"{path}: must be true or false",
        var type => throw new InvalidOperationException($"The inbox schema uses type '{type}', which the validator does not support."),
    };

    private static string? CheckObject(JsonElement value, JsonElement schema, string path)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return $"{path}: must be an object";
        }

        if (schema.TryGetProperty("required", out var required))
        {
            var missing = required.EnumerateArray().Select(r => r.GetString()!).FirstOrDefault(name => !value.TryGetProperty(name, out _));
            if (missing is not null)
            {
                return $"{path}.{missing}: is required";
            }
        }

        // Every object in these schemas is closed (additionalProperties: false).
        var properties = schema.GetProperty("properties");
        foreach (var property in value.EnumerateObject())
        {
            var problem = properties.TryGetProperty(property.Name, out var child)
                ? Check(property.Value, child, $"{path}.{property.Name}")
                : $"{path}: has a field the schema does not know";
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? CheckArray(JsonElement value, JsonElement schema, string path) =>
        value.ValueKind != JsonValueKind.Array
            ? $"{path}: must be an array"
            : value.EnumerateArray().Select((item, i) => Check(item, schema.GetProperty("items"), $"{path}[{i}]")).FirstOrDefault(p => p is not null);
}
