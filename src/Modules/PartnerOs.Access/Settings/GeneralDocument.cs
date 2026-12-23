using System.Globalization;
using System.Text.Json;
using PartnerOs.Access.Contracts;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.Access.Settings;

/// <summary>The General tab's document: its defaults, its JSON form and what may be saved (PRD S1 §5.6).</summary>
internal static class GeneralDocument
{
    private const int MaxNameLength = 100;

    private static readonly string[] Days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static GeneralSettings Default(IRunRetentionLimits limits) =>
        new("Partner OS", "UTC", new WorkingHours("09:00", "17:00", Days[..5]), limits.MaxDays);

    public static string ToJson(GeneralSettings settings) => JsonSerializer.Serialize(settings, Json);

    /// <summary>Null when a field is missing or has the wrong type.</summary>
    public static GeneralSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<GeneralSettings>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The document to store, trimmed and checked.</summary>
    public static PreparedDocument Prepare(string json, IRunRetentionLimits limits)
    {
        if (Parse(json) is not { } parsed)
        {
            return PreparedDocument.Refused("A field is missing or has the wrong type.");
        }

        var document = parsed with { Name = parsed.Name.Trim() };
        return Problem(document, limits) is { } problem ? PreparedDocument.Refused(problem) : PreparedDocument.Ready(ToJson(document));
    }

    /// <summary>Why it cannot be saved, naming the field; null when it can.</summary>
    public static string? Problem(GeneralSettings settings, IRunRetentionLimits limits)
    {
        if (string.IsNullOrWhiteSpace(settings.Name) || settings.Name.Length > MaxNameLength)
        {
            return $"name: give a name of 1 to {MaxNameLength} characters.";
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(settings.TimeZone, out var zone) || !zone.HasIanaId)
        {
            return "timeZone: use an IANA time zone, for example America/Chicago.";
        }

        return WorkingHoursProblem(settings.WorkingHours)
            ?? (settings.RunRetentionDays < limits.MinDays || settings.RunRetentionDays > limits.MaxDays
                ? $"runRetentionDays: use {limits.MinDays} to {limits.MaxDays} days."
                : null);
    }

    private static string? WorkingHoursProblem(WorkingHours hours)
    {
        if (!TryTime(hours.Start, out var start) || !TryTime(hours.End, out var end) || start >= end)
        {
            return "workingHours: use HH:mm times with the start before the end.";
        }

        return hours.Days.Count == 0 || hours.Days.Distinct(StringComparer.Ordinal).Count() != hours.Days.Count || hours.Days.Except(Days).Any()
            ? "workingHours: choose at least one day, from mon to sun."
            : null;
    }

    private static bool TryTime(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
