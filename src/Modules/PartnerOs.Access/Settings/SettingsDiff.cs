using System.Text.Json;
using System.Text.Json.Nodes;

namespace PartnerOs.Access.Settings;

/// <summary>One changed field, for example <c>schedules[Weekday mornings].cron</c>. Null = not there.</summary>
internal sealed record SettingsChange(string Path, JsonNode? Before, JsonNode? After);

/// <summary>
/// The fields that differ between two settings documents (ADR-0010 §3). List entries with an <c>id</c> are matched by
/// it, so a reordered list is no change and a renamed schedule is one; other lists are compared as one value.
/// </summary>
internal static class SettingsDiff
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static List<SettingsChange> Between(string? before, string after)
    {
        var changes = new List<SettingsChange>();
        Compare(string.Empty, before is null ? null : JsonNode.Parse(before), JsonNode.Parse(after), changes);
        return changes;
    }

    public static string ToJson(List<SettingsChange> changes) => JsonSerializer.Serialize(changes, Json);

    private static void Compare(string path, JsonNode? before, JsonNode? after, List<SettingsChange> changes)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            return;
        }

        if (after is JsonObject to && (before is JsonObject || path.Length == 0))
        {
            CompareObjects(path, before as JsonObject ?? [], to, changes);
        }
        else if (ById(before) is { } from && ById(after) is { } next)
        {
            CompareLists(path, from, next, changes);
        }
        else
        {
            changes.Add(new SettingsChange(path, before?.DeepClone(), after?.DeepClone()));
        }
    }

    private static void CompareObjects(string path, JsonObject before, JsonObject after, List<SettingsChange> changes)
    {
        foreach (var name in after.Select(p => p.Key).Union(before.Select(p => p.Key), StringComparer.Ordinal))
        {
            Compare(path.Length == 0 ? name : $"{path}.{name}", before[name], after[name], changes);
        }
    }

    private static void CompareLists(string path, Dictionary<string, JsonObject> before, Dictionary<string, JsonObject> after, List<SettingsChange> changes)
    {
        foreach (var id in after.Keys.Union(before.Keys, StringComparer.Ordinal))
        {
            var from = before.GetValueOrDefault(id);
            var to = after.GetValueOrDefault(id);
            Compare($"{path}[{(to ?? from)!["name"]?.ToString() ?? id}]", from, to, changes);
        }
    }

    /// <summary>The entries by id when every entry is an object with one; a missing list counts as empty.</summary>
    private static Dictionary<string, JsonObject>? ById(JsonNode? node)
    {
        if (node is null)
        {
            return [];
        }

        return node is JsonArray list && list.All(e => e is JsonObject o && o["id"] is not null)
            ? list.ToDictionary(e => e!["id"]!.ToString(), e => (JsonObject)e!, StringComparer.Ordinal)
            : null;
    }
}
