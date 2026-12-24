using System.Globalization;
using System.Text.Json;
using PartnerOs.Intake.Contracts;

namespace PartnerOs.Intake.Mapping;

/// <summary>
/// Maps a source-shaped item, from a fixture or an inbox file, to <see cref="NormalizedSignal"/>. Field mapping only:
/// no content is interpreted, filtered or rewritten here (ADR-0004 §4, ADR-0006). Fields a connector may not return
/// (recipients, mentions, bot flag, event, type) are optional.
/// </summary>
internal static class SourceItemMapper
{
    public static NormalizedSignal Map(string source, JsonElement item, SourceProvenance provenance) => source switch
    {
        "email" => MapEmail(item, provenance),
        "chat" => MapChat(item, provenance),
        "tracker" => MapTracker(item, provenance),
        "mr" => MapMergeRequest(item, provenance),
        _ => throw new InvalidDataException($"No mapping for source '{source}'."),
    };

    private static NormalizedSignal MapEmail(JsonElement item, SourceProvenance provenance)
    {
        var attributes = new Dictionary<string, string>
        {
            ["threadId"] = Text(item, "threadId"),
            ["to"] = List(item, "to"),
        };
        if (item.TryGetProperty("headers", out var headers))
        {
            foreach (var header in headers.EnumerateObject())
            {
                attributes[$"header.{header.Name}"] = header.Value.GetString() ?? string.Empty;
            }
        }

        return new NormalizedSignal(provenance, Text(item, "from"), Time(item, "receivedAt"),
            Text(item, "subject"), Text(item, "body"), attributes);
    }

    private static NormalizedSignal MapChat(JsonElement item, SourceProvenance provenance)
    {
        var attributes = new Dictionary<string, string>
        {
            ["channel"] = Text(item, "channel"),
            ["threadId"] = Text(item, "threadId"),
            ["mentions"] = List(item, "mentions"),
            ["isBot"] = Flag(item, "isBot"),
        };
        return new NormalizedSignal(provenance, Text(item, "user"), Time(item, "ts"),
            Text(item, "channel"), Text(item, "text"), attributes);
    }

    private static NormalizedSignal MapTracker(JsonElement item, SourceProvenance provenance)
    {
        var issue = item.GetProperty("issue");
        var attributes = new Dictionary<string, string>
        {
            ["event"] = OptionalText(item, "event"),
            ["issueKey"] = Text(issue, "key"),
            ["issueType"] = OptionalText(issue, "type"),
            ["isBot"] = Flag(item, "isBot"),
        };
        if (issue.TryGetProperty("priority", out var priority))
        {
            attributes["priority"] = priority.GetString() ?? string.Empty;
        }

        var title = $"{Text(issue, "key")}: {Text(issue, "summary")}";
        return new NormalizedSignal(provenance, Text(item, "author"), Time(item, "created"),
            title, Text(item, "body"), attributes);
    }

    private static NormalizedSignal MapMergeRequest(JsonElement item, SourceProvenance provenance)
    {
        var mrIid = item.GetProperty("mrIid").GetInt32().ToString(CultureInfo.InvariantCulture);
        var attributes = new Dictionary<string, string>
        {
            ["project"] = Text(item, "project"),
            ["mrIid"] = mrIid,
            ["kind"] = OptionalText(item, "kind"),
            ["isBot"] = Flag(item, "isBot"),
        };
        return new NormalizedSignal(provenance, Text(item, "author"), Time(item, "createdAt"),
            $"{Text(item, "project")}!{mrIid}", Text(item, "body"), attributes);
    }

    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? string.Empty;

    private static string Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.GetBoolean() ? "true" : "false";

    private static string OptionalText(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string List(JsonElement element, string name) =>
        element.TryGetProperty(name, out var values) ? string.Join(',', values.EnumerateArray().Select(e => e.GetString())) : string.Empty;

    /// <summary>In UTC: the database column takes no other offset.</summary>
    private static DateTimeOffset Time(JsonElement element, string name) =>
        DateTimeOffset.Parse(Text(element, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime();
}
