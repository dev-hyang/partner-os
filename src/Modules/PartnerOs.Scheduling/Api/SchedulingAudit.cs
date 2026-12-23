using System.Text.Json;
using PartnerOs.Audit.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.RunLog;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Audit requests for schedule changes and run controls (PRD S1 §5.4: "changing a schedule writes an AuditEvent with
/// the before and after values"). Settings and counts only, never source text.
/// </summary>
internal static class SchedulingAudit
{
    /// <summary>L1: a reversible write to the system's own data (ADR-0003 §2).</summary>
    private const short Level = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, object?> Snapshot(ScanSchedule schedule) => new(StringComparer.Ordinal)
    {
        ["name"] = schedule.Name,
        ["cron"] = schedule.Cron,
        ["timeZone"] = schedule.TimeZone,
        ["sources"] = schedule.Sources.Order(StringComparer.Ordinal).ToList(),
        ["lookBackMinutes"] = (int)schedule.LookBack.TotalMinutes,
        ["catchUpMinutes"] = (int)schedule.CatchUpWindow.TotalMinutes,
        ["enabled"] = schedule.Enabled,
    };

    /// <summary>Only the fields that changed, before and after; a new schedule has an empty before.</summary>
    public static AuditRequested ScheduleChange(
        Caller caller, string action, Guid scheduleId, Dictionary<string, object?> before, Dictionary<string, object?> after, DateTimeOffset now)
    {
        var changed = after.Keys.Where(k => !Same(before.GetValueOrDefault(k), after[k])).ToList();
        return Request(
            caller, $"schedule.{action}", $"schedule:{scheduleId}",
            changed.Where(before.ContainsKey).ToDictionary(k => k, k => before[k]),
            changed.ToDictionary(k => k, k => after[k]),
            now);
    }

    /// <summary>"Pause all" and "Resume all": one entry for the workspace, since no schedule's settings change (ADR-0020 condition 4).</summary>
    public static AuditRequested PauseAll(Caller caller, bool paused, DateTimeOffset now) =>
        Request(
            caller, paused ? "schedule.pause_all" : "schedule.resume_all", "schedules",
            new() { ["paused"] = !paused }, new() { ["paused"] = paused }, now);

    /// <summary>A restore of the whole set, with every schedule before and after (ADR-0020 condition 2).</summary>
    public static AuditRequested Restore(Caller caller, int version, ScheduleSnapshot before, ScheduleSnapshot after, DateTimeOffset now) =>
        Request(
            caller, "settings.restore", "settings:schedules",
            new() { ["schedules"] = before.Schedules },
            new() { ["restoredVersion"] = version, ["schedules"] = after.Schedules },
            now);

    /// <summary>Scan now, retry, cancel and acknowledge.</summary>
    public static AuditRequested RunControl(
        Caller caller, string action, string target, Dictionary<string, object?> before, Dictionary<string, object?> after, DateTimeOffset now) =>
        Request(caller, $"run.{action}", target, before, after, now);

    /// <summary>
    /// A retention pass removed run records (PRD S1 §5.4). Counts and dates only; the actor is the system, since a
    /// configured window, not a person, decided it. Failures removed by the cap are counted apart: nobody saw them.
    /// </summary>
    public static AuditRequested Retention(Guid workspaceId, RetentionBatch batch, RetentionWindow window, DateTimeOffset now) =>
        new(
            Guid.CreateVersion7(),
            workspaceId,
            now,
            "system",
            "run.retention",
            "runs",
            Level,
            "allow",
            JsonSerializer.Serialize(new
            {
                runs = batch.Runs,
                unacknowledgedFailures = batch.UnacknowledgedFailures,
                oldestStartedAt = batch.Oldest,
                newestStartedAt = batch.Newest,
            }, Json),
            JsonSerializer.Serialize(new
            {
                runs = 0,
                retentionDays = window.Days,
                cutoff = window.Cutoff,
                unacknowledgedCapDays = window.CapDays,
                unacknowledgedCutoff = window.CapCutoff,
            }, Json),
            System.Diagnostics.Activity.Current?.TraceId.ToString());

    private static AuditRequested Request(
        Caller caller, string action, string target, Dictionary<string, object?> before, Dictionary<string, object?> after, DateTimeOffset now) =>
        new(
            Guid.CreateVersion7(),
            caller.WorkspaceId,
            now,
            $"user:{caller.UserId}",
            action,
            target,
            Level,
            "allow",
            JsonSerializer.Serialize(before, Json),
            JsonSerializer.Serialize(after, Json),
            caller.TraceId);

    private static bool Same(object? left, object? right) =>
        JsonSerializer.Serialize(left, Json) == JsonSerializer.Serialize(right, Json);
}
