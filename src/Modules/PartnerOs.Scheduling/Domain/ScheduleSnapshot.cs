using System.Text.Json;

namespace PartnerOs.Scheduling.Domain;

/// <summary>One schedule in a snapshot: what a person sets, in the units of the API.</summary>
internal sealed record ScheduleSnapshotItem(
    Guid Id, string Name, string Cron, string TimeZone, IReadOnlyList<string> Sources, int LookBackMinutes, int CatchUpMinutes, bool Enabled)
{
    public static ScheduleSnapshotItem Of(ScanSchedule s) => new(
        s.Id, s.Name, s.Cron, s.TimeZone, s.Sources.Order(StringComparer.Ordinal).ToList(),
        (int)s.LookBack.TotalMinutes, (int)s.CatchUpWindow.TotalMinutes, s.Enabled);

    public ScheduleSpec Spec() =>
        new(Name, Cron, TimeZone, Sources, TimeSpan.FromMinutes(LookBackMinutes), TimeSpan.FromMinutes(CatchUpMinutes), Enabled);
}

/// <summary>
/// The complete Schedules tab (ADR-0020): every schedule of the workspace. "Pause all" and fire positions are not
/// settings, so they are left out and a restore cannot change them.
/// </summary>
internal sealed record ScheduleSnapshot(IReadOnlyList<ScheduleSnapshotItem> Schedules)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public static ScheduleSnapshot Of(IEnumerable<ScanSchedule> schedules) =>
        new(schedules.OrderBy(s => s.Id).Select(ScheduleSnapshotItem.Of).ToList());

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null when the text is not a snapshot this version of the app understands.</summary>
    public static ScheduleSnapshot? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ScheduleSnapshot>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The first schedule that could not be saved today, and why; null when all can (condition 2).</summary>
    public string? Problem(IReadOnlyCollection<string> configuredSources)
    {
        if (Schedules.GroupBy(s => s.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return $"Two schedules are named '{twice.Key}'.";
        }

        return Schedules
            .Select(s => s.Spec().Problem(configuredSources) is { } problem ? $"'{s.Name}': {problem}" : null)
            .FirstOrDefault(p => p is not null);
    }
}
