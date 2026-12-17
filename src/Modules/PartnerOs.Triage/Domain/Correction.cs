using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Domain;

/// <summary>
/// A person's correction of one classifier field on one signal (ADR-0019 §5): evaluation feedback, never part of the
/// committed golden set. Values are codes or signal keys, never signal text.
/// </summary>
internal sealed class Correction
{
    private Correction()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid SignalId { get; private set; }
    public string SignalKey { get; private set; } = "";
    public string Source { get; private set; } = "";
    public string Field { get; private set; } = "";
    public string ModelValue { get; private set; } = "";
    public string CorrectedValue { get; private set; } = "";
    public string CorrectedBy { get; private set; } = "";
    public DateTimeOffset CorrectedAt { get; private set; }
    public string? Model { get; private set; }
    public string? PromptVersion { get; private set; }

    public static Correction Record(
        Guid candidateId, SignalClassification signal, string field, string? modelValue, string correctedValue, string correctedBy, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        WorkspaceId = signal.WorkspaceId,
        CandidateId = candidateId,
        SignalId = signal.SignalId,
        SignalKey = signal.SignalKey ?? signal.SignalId.ToString(),
        Source = signal.Source ?? "unknown",
        Field = field,
        ModelValue = modelValue ?? CorrectionFields.None,
        CorrectedValue = correctedValue,
        CorrectedBy = correctedBy,
        CorrectedAt = now,
        Model = signal.Model,
        PromptVersion = signal.PromptVersion,
    };
}

/// <summary>The fields a person can correct directly, and their allowed values. Duplicate links change through merge and split.</summary>
internal static partial class CorrectionFields
{
    public const string Type = "type";
    public const string Urgency = "urgency";
    public const string Service = "service";
    public const string Duplicate = "duplicate";
    public const string None = "none";

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal) { "feature", "bug", "question", "incident", "chore" };
    private static readonly HashSet<string> Urgencies = new(StringComparer.Ordinal) { "critical", "high", "normal", "low" };

    /// <summary>Null when the value is allowed for the field; otherwise why not.</summary>
    public static string? Problem(string field, string? value) => field switch
    {
        Type => value is not null && Types.Contains(value) ? null : "type must be one of " + string.Join(", ", Types) + ".",
        Urgency => value is not null && Urgencies.Contains(value) ? null : "urgency must be one of " + string.Join(", ", Urgencies) + ".",
        Service => value is not null && ServiceCode().IsMatch(value) ? null : "service must be a service code (lower-case letters, digits and hyphens).",
        _ => "field must be type, urgency or service.",
    };

    /// <summary>The classifier's value of a field on a signal.</summary>
    public static string? ModelValue(SignalClassification signal, string field) => field switch
    {
        Type => signal.Type,
        Urgency => signal.Urgency,
        Service => signal.Service,
        _ => null,
    };

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceCode();
}
