using System.Text.Json;
using PartnerOs.Audit.Contracts;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Api;

/// <summary>
/// The audit request for a review action (ADR-0019 §4): state plus the fields that changed, before and after. Never
/// source text; values are the stored (tokenized) form, never re-identified (ADR-0019 cond. 3).
/// </summary>
internal static class ActionAudit
{
    /// <summary>L1: a reversible write to the system's own data (ADR-0003 §2).</summary>
    private const short Level = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, object?> Snapshot(Candidate candidate) => new(StringComparer.Ordinal)
    {
        ["state"] = Candidate.Lower(candidate.State),
        ["type"] = candidate.PrimaryType,
        ["urgency"] = candidate.Urgency,
        ["needsHuman"] = candidate.NeedsHuman,
        ["snoozedUntil"] = candidate.SnoozedUntil,
        ["dismissReason"] = candidate.DismissReason,
        ["mergedInto"] = candidate.MergedInto,
        ["signals"] = candidate.SignalIds.Order().ToList(),
    };

    public static AuditRequested Request(
        ActionContext context, string action, Guid target, Dictionary<string, object?> before, Dictionary<string, object?> after,
        DateTimeOffset now)
    {
        var changed = after.Keys.Where(k => k == "state" || !Same(before.GetValueOrDefault(k), after[k])).ToList();
        return new AuditRequested(
            Guid.CreateVersion7(),
            context.WorkspaceId,
            now,
            $"user:{context.UserId}",
            $"candidate.{action}",
            $"candidate:{target}",
            Level,
            "allow",
            JsonSerializer.Serialize(changed.ToDictionary(k => k, k => before.GetValueOrDefault(k)), Json),
            JsonSerializer.Serialize(changed.ToDictionary(k => k, k => after[k]), Json),
            context.TraceId);
    }

    private static bool Same(object? left, object? right) =>
        JsonSerializer.Serialize(left, Json) == JsonSerializer.Serialize(right, Json);
}
