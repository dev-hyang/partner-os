using PartnerOs.SharedKernel.Ai;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Api;

/// <summary>What batch accept needs to know about one Candidate, loaded fresh for the preview and again for the accept.</summary>
/// <param name="HasCandidateLink">A duplicate or related relation to another Candidate's signal that nobody confirmed.</param>
/// <param name="Confirmed">Member signals a person put here (a merge), so their grouping is confirmed.</param>
internal sealed record BatchFacts(Candidate Candidate, IReadOnlyList<SignalClassification> Members, bool HasCandidateLink, IReadOnlySet<Guid> Confirmed);

/// <summary>
/// Which Candidates batch accept may take (ADR-0019 §6 and condition 4). Strict by design: self-reported confidence is
/// poorly calibrated, so the threshold is per model and a model without a measured one qualifies nothing.
/// </summary>
internal static class BatchRules
{
    public const int MaxItems = 20;

    /// <summary>Null when the Candidate qualifies now; otherwise the first reason it does not.</summary>
    public static string? Exclusion(BatchFacts facts, BatchThresholds thresholds, DateTimeOffset now)
    {
        var (candidate, members) = (facts.Candidate, facts.Members);
        var memberProblem = members.Count != candidate.SignalIds.Count || members.Any(m => m.Status != TriageStatus.Classified)
            ? "needs a human or is not classified"
            : members.Any(m => m.Reason?.StartsWith(Reasons.Disagreement, StringComparison.Ordinal) == true) ? "second opinion disagreed"
            : members.Any(m => m.InjectionRules is not null || m.Injection is not null and not "none") ? "injection suspected"
            : null;
        return candidate.EffectiveState(now) != CandidateState.Open ? "not open"
            : candidate.NeedsHuman ? "needs a human or is not classified"
            : memberProblem
            ?? (facts.HasCandidateLink ? "unconfirmed duplicate or related candidate"
            : candidate.SignalIds.Skip(1).Any(id => !facts.Confirmed.Contains(id)) ? "grouped as duplicates by the model, not confirmed"
            : ConfidenceProblem(members, thresholds));
    }

    private static string? ConfidenceProblem(IReadOnlyList<SignalClassification> members, BatchThresholds thresholds)
    {
        foreach (var member in members)
        {
            if (thresholds.For(member.Model) is not { } from)
            {
                return "no batch threshold measured for its model";
            }

            if (member.Confidence is not { } confidence || confidence < from)
            {
                return "confidence below its model's batch threshold";
            }
        }

        return null;
    }
}

/// <summary>Stored model name (the provider's name, or the fake's id) to its batch-accept threshold, from the catalog.</summary>
internal sealed class BatchThresholds(IReadOnlyDictionary<string, double> byModel)
{
    public double? For(string? model) => model is not null && byModel.TryGetValue(model, out var from) ? from : null;

    public static BatchThresholds From(ModelCatalogOptions catalog)
    {
        var byModel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, model) in catalog.Models)
        {
            if (model.BatchAcceptFrom is not { } from)
            {
                continue;
            }

            byModel[StoredName(catalog, id, model)] = from;
        }

        return new BatchThresholds(byModel);
    }

    /// <summary>The name a classification records for a catalog model.</summary>
    public static string StoredName(ModelCatalogOptions catalog, string id, AiModel model) =>
        catalog.Endpoints.TryGetValue(model.Endpoint, out var endpoint) && endpoint.Kind == "fake"
            ? FakeClassifierChatClient.ModelId
            : model.ProviderModel ?? id;
}
