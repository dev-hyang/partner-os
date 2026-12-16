using PartnerOs.Intake.Contracts;
using PartnerOs.Triage.Classification;
using ClassificationValue = PartnerOs.Triage.Classification.Classification;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Pipeline;

/// <summary>Maps Intake's read model to the classifier and the classifier's result to what Triage stores.</summary>
internal static class TriageMapping
{
    /// <summary>Candidates are named to the model by their "source:sourceId" key; only those keys are valid answers.</summary>
    public static ClassificationRequest ToRequest(SignalForTriage signal, Guid workspaceId)
    {
        ArgumentNullException.ThrowIfNull(signal);
        var candidates = signal.Candidates
            .Select(c => new CandidateRef(c.Key, c.Source, c.Title, c.Excerpt, c.Score, c.Kind, c.Evidence))
            .ToList();
        return new ClassificationRequest(signal.Key, signal.Source, signal.Author, signal.Title, signal.Body, candidates, workspaceId);
    }

    public static ClassifiedFields ToFields(ClassificationValue value, SignalForTriage signal)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(signal);
        return new ClassifiedFields(
            value.IsRequest,
            Code(value.Type),
            Code(value.Urgency),
            value.Service,
            value.Summary,
            Code(value.Injection),
            Find(signal, value.DuplicateOf)?.SignalId,
            value.Confidence);
    }

    public static CallTotals Totals(ClassificationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new CallTotals(
            result.Calls.Count > 0 ? result.Calls[^1].Model : null,
            result.PromptVersion,
            result.Calls.Sum(c => c.InputTokens),
            result.Calls.Sum(c => c.OutputTokens),
            result.CostUsd);
    }

    public static MatchedSignal? Find(SignalForTriage signal, string? key) =>
        key is null ? null : signal.Candidates.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.Ordinal));

    public static string Code<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();
}
