using System.Globalization;
using System.Text.Json;
using PartnerOs.Intake.Contracts;

namespace PartnerOs.Intake.Fixtures;

/// <summary>
/// Maps source-shaped fixture items to <see cref="NormalizedSignal"/>. Field mapping only: no content is
/// interpreted, filtered or rewritten here (ADR-0004 §4, ADR-0006).
/// </summary>
internal static class FixtureMapper
{
    public const string FixtureVersion = "1";

    public static NormalizedSignal Map(string source, JsonElement item, DateTimeOffset fetchedAt) => source switch
    {
        "email" => MapEmail(item, fetchedAt),
        "chat" => MapChat(item, fetchedAt),
        "tracker" => MapTracker(item, fetchedAt),
        "mr" => MapMergeRequest(item, fetchedAt),
        _ => throw new InvalidDataException($"No fixture mapping for source '{source}'."),
    };

    private static NormalizedSignal MapEmail(JsonElement item, DateTimeOffset fetchedAt)
    {
        var attributes = new Dictionary<string, string>
        {
            ["threadId"] = Text(item, "threadId"),
            ["to"] = string.Join(',', item.GetProperty("to").EnumerateArray().Select(e => e.GetString())),
        };
        if (item.TryGetProperty("headers", out var headers))
        {
            foreach (var header in headers.EnumerateObject())
            {
                attributes[$"header.{header.Name}"] = header.Value.GetString() ?? string.Empty;
            }
        }

        return Build("email", item, fetchedAt, Text(item, "from"), Time(item, "receivedAt"),
            Text(item, "subject"), Text(item, "body"), attributes);
    }

    private static NormalizedSignal MapChat(JsonElement item, DateTimeOffset fetchedAt)
    {
        var attributes = new Dictionary<string, string>
        {
            ["channel"] = Text(item, "channel"),
            ["threadId"] = Text(item, "threadId"),
            ["mentions"] = string.Join(',', item.GetProperty("mentions").EnumerateArray().Select(e => e.GetString())),
            ["isBot"] = Flag(item, "isBot"),
        };
        return Build("chat", item, fetchedAt, Text(item, "user"), Time(item, "ts"),
            Text(item, "channel"), Text(item, "text"), attributes);
    }

    private static NormalizedSignal MapTracker(JsonElement item, DateTimeOffset fetchedAt)
    {
        var issue = item.GetProperty("issue");
        var attributes = new Dictionary<string, string>
        {
            ["event"] = Text(item, "event"),
            ["issueKey"] = Text(issue, "key"),
            ["issueType"] = Text(issue, "type"),
            ["isBot"] = Flag(item, "isBot"),
        };
        if (issue.TryGetProperty("priority", out var priority))
        {
            attributes["priority"] = priority.GetString() ?? string.Empty;
        }

        var title = $"{Text(issue, "key")}: {Text(issue, "summary")}";
        return Build("tracker", item, fetchedAt, Text(item, "author"), Time(item, "created"),
            title, Text(item, "body"), attributes);
    }

    private static NormalizedSignal MapMergeRequest(JsonElement item, DateTimeOffset fetchedAt)
    {
        var mrIid = item.GetProperty("mrIid").GetInt32().ToString(CultureInfo.InvariantCulture);
        var attributes = new Dictionary<string, string>
        {
            ["project"] = Text(item, "project"),
            ["mrIid"] = mrIid,
            ["kind"] = Text(item, "kind"),
            ["isBot"] = Flag(item, "isBot"),
        };
        return Build("mr", item, fetchedAt, Text(item, "author"), Time(item, "createdAt"),
            $"{Text(item, "project")}!{mrIid}", Text(item, "body"), attributes);
    }

    private static NormalizedSignal Build(
        string source, JsonElement item, DateTimeOffset fetchedAt, string author, DateTimeOffset receivedAt,
        string title, string body, Dictionary<string, string> attributes)
    {
        var id = Text(item, "id");
        var provenance = new SourceProvenance(
            source, id, FixtureVersion, new Uri($"fixture://{source}/{id}"), fetchedAt, SignalOrigins.Fixture);
        return new NormalizedSignal(provenance, author, receivedAt, title, body, attributes);
    }

    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? string.Empty;

    private static string Flag(JsonElement element, string name) =>
        element.GetProperty(name).GetBoolean() ? "true" : "false";

    private static DateTimeOffset Time(JsonElement element, string name) =>
        DateTimeOffset.Parse(Text(element, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
