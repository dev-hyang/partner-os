using System.Text.Json;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Reads typed fields from model output and records an error code for anything missing, mistyped or too long,
/// instead of throwing: one bad field should not hide the others. Error codes never contain the field's value
/// (model output can echo untrusted text, and errors go to the run log).
/// </summary>
internal sealed class FieldReader(JsonElement element, List<string> errors, string prefix = "")
{
    public bool Bool(string name)
    {
        if (TryGet(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        Fail(name, "not_boolean");
        return false;
    }

    public string String(string name, int maxLength)
    {
        if (!TryGet(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            Fail(name, "not_string");
            return string.Empty;
        }

        var text = value.GetString()!.Trim();
        if (text.Length > maxLength)
        {
            Fail(name, "too_long");
        }

        return text;
    }

    /// <summary>A JSON number within [min, max]; anything else records an error and returns <paramref name="min"/>.</summary>
    public double Number(string name, double min, double max)
    {
        if (!TryGet(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number))
        {
            Fail(name, "not_number");
            return min;
        }

        if (double.IsNaN(number) || number < min || number > max)
        {
            Fail(name, "out_of_range");
            return min;
        }

        return number;
    }

    public TEnum Enum<TEnum>(string name)
        where TEnum : struct, Enum
    {
        if (TryGet(name, out var value) && value.ValueKind == JsonValueKind.String
            && System.Enum.TryParse<TEnum>(value.GetString(), ignoreCase: true, out var parsed)
            && System.Enum.IsDefined(parsed) && !int.TryParse(value.GetString(), out _))
        {
            return parsed;
        }

        Fail(name, "not_allowed_value");
        return default;
    }

    public IReadOnlyList<string> Strings(string name, int maxItems) =>
        Array(name, maxItems)
            .Where(item => item.ValueKind == JsonValueKind.String || Fail(name, "item_not_string"))
            .Select(item => item.GetString()!.Trim())
            .ToList();

    public IReadOnlyList<JsonElement> Objects(string name, int maxItems) =>
        Array(name, maxItems)
            .Where(item => item.ValueKind == JsonValueKind.Object || Fail(name, "item_not_object"))
            .ToList();

    private List<JsonElement> Array(string name, int maxItems)
    {
        if (!TryGet(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            Fail(name, "not_array");
            return [];
        }

        var items = value.EnumerateArray().ToList();
        if (items.Count > maxItems)
        {
            Fail(name, "too_many_items");
        }

        return items;
    }

    private bool TryGet(string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value);
    }

    private bool Fail(string name, string code)
    {
        errors.Add($"{prefix}{name}_{code}");
        return false;
    }
}
