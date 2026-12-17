using PartnerOs.Triage.Api;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Tests;

/// <summary>ADR-0019 condition 4: batch accept takes only what is safe to take without opening it.</summary>
public sealed class BatchRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly BatchThresholds Thresholds = new(new Dictionary<string, double>(StringComparer.Ordinal) { ["m"] = 0.9 });

    [Fact]
    public void A_single_confident_clean_open_candidate_qualifies()
    {
        Assert.Null(BatchRules.Exclusion(Facts(Member(0.95)), Thresholds, Now));
    }

    [Theory]
    [InlineData(0.85, "none", "m", "confidence below its model's batch threshold")]
    [InlineData(null, "none", "m", "confidence below its model's batch threshold")]
    [InlineData(0.99, "low", "m", "injection suspected")]
    [InlineData(0.99, "none", "other", "no batch threshold measured for its model")]
    public void A_member_signal_can_exclude_the_candidate(double? confidence, string injection, string model, string reason)
    {
        Assert.Equal(reason, BatchRules.Exclusion(Facts(Member(confidence, injection, model)), Thresholds, Now));
    }

    [Fact]
    public void Human_routing_links_unconfirmed_groups_and_state_exclude_it()
    {
        var routed = SignalClassification.Queue(Guid.Empty, Guid.NewGuid(), Now);
        routed.SendToHuman("low_confidence", new CallTotals("m", "v", 1, 1, 0), Now);
        var a = Member(0.95);
        var b = Member(0.95);
        var accepted = Facts(Member(0.95));
        accepted.Candidate.Accept(Now);

        Assert.Equal("needs a human or is not classified", BatchRules.Exclusion(Facts(routed), Thresholds, Now));
        Assert.Equal("unconfirmed duplicate or related candidate", BatchRules.Exclusion(Facts(Member(0.95)) with { HasCandidateLink = true }, Thresholds, Now));
        Assert.Equal("grouped as duplicates by the model, not confirmed", BatchRules.Exclusion(Facts(a, b), Thresholds, Now));
        Assert.Null(BatchRules.Exclusion(Facts(a, b) with { Confirmed = new HashSet<Guid> { b.SignalId } }, Thresholds, Now));
        Assert.Equal("not open", BatchRules.Exclusion(accepted, Thresholds, Now));
    }

    private static SignalClassification Member(double? confidence, string injection = "none", string model = "m")
    {
        var row = SignalClassification.Queue(Guid.Empty, Guid.NewGuid(), Now);
        row.Classify(new ClassifiedFields(true, "bug", "normal", "svc", "s", injection, null, confidence), new CallTotals(model, "v", 1, 1, 0), Now);
        return row;
    }

    private static BatchFacts Facts(params SignalClassification[] members)
    {
        var candidate = Candidate.Open(Guid.Empty, members.Select(m => m.SignalId), Now);
        candidate.Absorb("bug", "normal", Now);
        return new BatchFacts(candidate, members, false, new HashSet<Guid>());
    }
}
