using PartnerOs.Intake.Contracts;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Api;

/// <summary>Builds the API view of a Candidate from its stored rows. Model output passes through the re-identifier.</summary>
internal static class QueueProjection
{
    public static QueueItem Item(
        Candidate candidate, IReadOnlyList<SignalClassification> members, IReadOnlyDictionary<Guid, SignalForTriage> signals, Reidentifier names,
        DateTimeOffset now)
    {
        var lead = candidate.SignalIds.Select(id => signals.GetValueOrDefault(id)).FirstOrDefault(s => s is not null);
        var summary = candidate.SignalIds
            .Select(id => members.FirstOrDefault(m => m.SignalId == id))
            .FirstOrDefault(m => m?.Summary is not null)?.Summary;
        var reasons = members.Where(m => m.Status == TriageStatus.NeedsHuman && m.Reason is not null)
            .Select(m => m.Reason!).Distinct(StringComparer.Ordinal).ToList();
        var sources = candidate.SignalIds
            .Select(id => signals.GetValueOrDefault(id)?.Source ?? members.FirstOrDefault(m => m.SignalId == id)?.Source)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var flags = new QueueFlags(
            members.Any(m => m.InjectionFlagged),
            reasons.Any(r => r.StartsWith(Reasons.Disagreement, StringComparison.Ordinal)),
            members.Sum(m => m.SecretsShared));
        return new QueueItem(
            candidate.Id,
            Lower(candidate.EffectiveState(now)),
            candidate.PrimaryType,
            candidate.Urgency,
            candidate.NeedsHuman,
            reasons,
            candidate.SignalIds.Count,
            sources,
            lead?.Title,
            names.Restore(summary),
            members.Where(m => m.Confidence is not null).Select(m => m.Confidence).Min(),
            flags,
            members.Max(m => m.ReceivedAt) ?? candidate.CreatedAt,
            candidate.UpdatedAt,
            candidate.Version,
            new ReviewView(candidate.SnoozedUntil, candidate.DismissReason, candidate.MergedInto));
    }

    public static SignalView Signal(Guid id, SignalClassification? stored, SignalForTriage? raw, Reidentifier names) => new(
        id,
        raw?.Key ?? stored?.SignalKey ?? id.ToString(),
        raw?.Source ?? stored?.Source ?? "unknown",
        raw?.Author,
        raw?.ReceivedAt,
        raw?.Title,
        raw?.Body,
        stored is null ? "unknown" : Lower(stored.Status),
        stored?.Type,
        stored?.Urgency,
        stored?.Service,
        names.Restore(stored?.Summary),
        stored?.Injection,
        stored?.InjectionRules?.Split(',') ?? [],
        stored?.Confidence,
        stored?.Reason,
        stored?.Model,
        stored?.PromptVersion);

    public static RelationView Relation(Relation relation, IReadOnlyDictionary<Guid, string> keys, Reidentifier names)
    {
        var shown = relation.RelatedRef;
        if (shown.StartsWith("signal:", StringComparison.Ordinal) && Guid.TryParse(shown.AsSpan(7), out var id) && keys.TryGetValue(id, out var key))
        {
            shown = "signal:" + key;
        }

        return new RelationView(Lower(relation.Kind), shown, relation.Score, names.Restore(relation.Evidence));
    }

    /// <summary>Enum names in snake case, as stored and as the API speaks them.</summary>
    public static string Lower<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return string.Concat(name.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    }
}
