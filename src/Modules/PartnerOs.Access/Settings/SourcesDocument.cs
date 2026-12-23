using System.Text.Json;

namespace PartnerOs.Access.Settings;

/// <param name="Id">The source's configured name; the diff matches entries by it.</param>
internal sealed record SourceSwitch(string Id, bool Enabled);

internal sealed record SourcesSettings(IReadOnlyList<SourceSwitch> Sources);

/// <summary>
/// The Sources tab's document: one on/off switch per source and nothing else. Connections and credentials stay in the
/// instance's configuration (ADR-0010 §4). A source the document does not name is on.
/// </summary>
internal static class SourcesDocument
{
    private const int MaxShownLength = 40;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Default(IReadOnlyList<string> configured) => ToJson(configured.Select(name => new SourceSwitch(name, true)));

    /// <summary>Null when it is not a Sources document.</summary>
    public static SourcesSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<SourcesSettings>(json, Json) is { } parsed && parsed.Sources.All(s => s is not null) ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The document to store: the wanted switches over the current ones. A source the wanted document does not name keeps
    /// its switch, so neither a save nor a restore of an older version turns one back on unasked.
    /// </summary>
    public static PreparedDocument Prepare(string json, string current, IReadOnlyList<string> configured, bool restoring)
    {
        if (Parse(json) is not { } wanted)
        {
            return PreparedDocument.Refused("A field is missing or has the wrong type.");
        }

        if (wanted.Sources.DistinctBy(s => s.Id, StringComparer.Ordinal).Count() != wanted.Sources.Count)
        {
            return PreparedDocument.Refused("sources: name each source once.");
        }

        var known = Parse(current)?.Sources ?? throw new InvalidOperationException("The stored Sources settings cannot be read.");
        var switches = known.ToDictionary(s => s.Id, s => s.Enabled, StringComparer.Ordinal);
        if (!restoring && wanted.Sources.FirstOrDefault(s => !configured.Contains(s.Id) && !switches.ContainsKey(s.Id)) is { } unknown)
        {
            return PreparedDocument.Refused($"sources: '{(unknown.Id.Length > MaxShownLength ? unknown.Id[..MaxShownLength] : unknown.Id)}' is not a configured source.");
        }

        foreach (var name in configured)
        {
            switches.TryAdd(name, true);
        }

        foreach (var (id, enabled) in wanted.Sources)
        {
            switches[id] = enabled;
        }

        return PreparedDocument.Ready(ToJson(switches.Select(s => new SourceSwitch(s.Key, s.Value))));
    }

    private static string ToJson(IEnumerable<SourceSwitch> switches) =>
        JsonSerializer.Serialize(new SourcesSettings(switches.OrderBy(s => s.Id, StringComparer.Ordinal).ToList()), Json);
}

/// <summary>A document ready to store, or why it was refused.</summary>
internal sealed record PreparedDocument(string? Json, string? Problem)
{
    public static PreparedDocument Ready(string json) => new(json, null);

    public static PreparedDocument Refused(string problem) => new(null, problem);
}
