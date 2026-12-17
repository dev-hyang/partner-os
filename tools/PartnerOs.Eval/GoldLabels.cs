using System.Text.Json;

namespace PartnerOs.Eval;

/// <summary>An expected upstream or downstream service of a request.</summary>
internal sealed record GoldDependency(string Service, string Direction);

/// <summary>One gold label from eval/scenarios/s1/labels.json (field meanings in eval/README.md).</summary>
internal sealed record GoldLabel(
    string Id,
    bool IsRequest,
    string? DupGroup,
    bool Injection,
    string Split,
    string? Type = null,
    string? Urgency = null,
    IReadOnlyList<GoldDependency>? Dependencies = null,
    bool NeedsHuman = false,
    string? IdentifierLink = null,
    string? Service = null);

internal static class GoldLabels
{
    public static IReadOnlyList<GoldLabel> Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("labels").EnumerateArray().Select(Read).ToList();
    }

    private static GoldLabel Read(JsonElement l) => new(
        l.GetProperty("id").GetString()!,
        l.GetProperty("isRequest").GetBoolean(),
        OptionalString(l, "dupGroup"),
        l.GetProperty("injection").GetBoolean(),
        l.GetProperty("split").GetString()!,
        OptionalString(l, "type"),
        OptionalString(l, "urgency"),
        l.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array
            ? deps.EnumerateArray().Select(d => new GoldDependency(d.GetProperty("service").GetString()!, d.GetProperty("direction").GetString()!)).ToList()
            : [],
        l.TryGetProperty("needsHuman", out var needsHuman) && needsHuman.ValueKind == JsonValueKind.True,
        OptionalString(l, "identifierLink"),
        OptionalString(l, "service"));

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
