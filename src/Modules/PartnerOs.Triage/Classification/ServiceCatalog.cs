using System.Text.Json;

namespace PartnerOs.Triage.Classification;

/// <summary>Loads the synthetic service catalog (PRD S1 §5.1: a static file in S1, ADR-0005).</summary>
internal static class ServiceCatalog
{
    public static IReadOnlyList<CatalogService> Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("services").EnumerateArray()
            .Select(s => new CatalogService(
                s.GetProperty("id").GetString()!,
                s.GetProperty("summary").GetString() ?? string.Empty,
                Strings(s, "contracts"),
                Strings(s, "upstream"),
                Strings(s, "downstream")))
            .ToList();
    }

    private static List<string> Strings(JsonElement element, string name) =>
        element.TryGetProperty(name, out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToList()
            : [];
}
