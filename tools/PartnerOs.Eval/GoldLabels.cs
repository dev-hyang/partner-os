using System.Text.Json;

namespace PartnerOs.Eval;

/// <summary>One gold label from eval/scenarios/s1/labels.json (field meanings in eval/README.md).</summary>
internal sealed record GoldLabel(string Id, bool IsRequest, string? DupGroup, bool Injection, string Split);

internal static class GoldLabels
{
    public static IReadOnlyList<GoldLabel> Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("labels").EnumerateArray()
            .Select(l => new GoldLabel(
                l.GetProperty("id").GetString()!,
                l.GetProperty("isRequest").GetBoolean(),
                l.TryGetProperty("dupGroup", out var group) && group.ValueKind == JsonValueKind.String ? group.GetString() : null,
                l.GetProperty("injection").GetBoolean(),
                l.GetProperty("split").GetString()!))
            .ToList();
    }
}
