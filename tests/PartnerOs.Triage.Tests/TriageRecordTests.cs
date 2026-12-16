using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Pipeline;

namespace PartnerOs.Triage.Tests;

/// <summary>What Triage stores per signal and per Candidate (ADR-0017 §5–§7; PRD S1 US-2, §8).</summary>
public sealed class TriageRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_highest_urgency_of_the_member_signals_wins_and_the_first_type_stays()
    {
        var candidate = Candidate.Open(Workspaces.Default, [Guid.NewGuid()], Now);

        candidate.Absorb("bug", "normal", Now);
        candidate.Absorb("feature", "critical", Now);
        candidate.Absorb("question", "low", Now);

        Assert.Equal(("bug", "critical", false), (candidate.PrimaryType, candidate.Urgency, candidate.NeedsHuman));
    }

    [Fact]
    public void A_candidate_needs_a_human_only_while_none_of_its_signals_is_classified_and_then_has_no_urgency()
    {
        var unsure = Candidate.Open(Workspaces.Default, [Guid.NewGuid()], Now);
        unsure.Absorb(type: null, urgency: null, Now);
        Assert.Equal((true, (string?)null), (unsure.NeedsHuman, unsure.Urgency));

        unsure.Absorb("incident", "high", Now);
        Assert.Equal((false, "high"), (unsure.NeedsHuman, unsure.Urgency));

        unsure.Absorb(type: null, urgency: null, Now);
        Assert.Equal((false, "high"), (unsure.NeedsHuman, unsure.Urgency));
    }

    [Fact]
    public void A_failed_call_keeps_the_signal_pending_until_the_last_attempt_then_it_needs_a_human()
    {
        var record = SignalClassification.Queue(Workspaces.Default, Guid.NewGuid(), Now);

        Assert.False(record.Fail("HttpRequestException", maxAttempts: 2, Now));
        Assert.Equal((TriageStatus.Pending, 1), (record.Status, record.Attempts));

        Assert.True(record.Fail("TaskCanceledException", maxAttempts: 2, Now));
        Assert.Equal((TriageStatus.NeedsHuman, "error:TaskCanceledException"), (record.Status, record.Reason));
    }

    [Fact]
    public void A_classified_signal_keeps_tokens_and_a_summary_of_at_most_280_characters_and_an_unpriced_call_has_no_cost()
    {
        var record = SignalClassification.Queue(Workspaces.Default, Guid.NewGuid(), Now);
        var fields = new ClassifiedFields(true, "bug", "high", "payments", new string('x', 400), "none", null);

        record.Classify(fields, new CallTotals("qwen3.8-27b", ClassifierPrompt.Version, 900, 100, CostUsd: null), Now);

        Assert.Equal(SignalClassification.MaxSummary, record.Summary!.Length);
        Assert.Equal((1000L, (decimal?)null), (record.InputTokens + record.OutputTokens, record.CostUsd));
        Assert.Throws<InvalidOperationException>(() => record.SendToHuman("validation_failed", CallTotals.None, Now));
    }

    [Fact]
    public void A_low_confidence_answer_needs_a_human_but_keeps_its_fields_for_the_reviewer()
    {
        var record = SignalClassification.Queue(Workspaces.Default, Guid.NewGuid(), Now);
        var fields = new ClassifiedFields(true, "bug", "high", null, "Checkout fails for some users.", "none", null, 0.4);

        record.SendToHuman("low_confidence", new CallTotals("qwen3.8-27b", ClassifierPrompt.Version, 900, 100, 0), Now, fields);

        Assert.Equal((TriageStatus.NeedsHuman, "low_confidence"), (record.Status, record.Reason));
        Assert.Equal(("bug", "Checkout fails for some users.", (double?)0.4), (record.Type, record.Summary, record.Confidence));
    }

    [Fact]
    public void Candidates_are_offered_by_key_and_the_answer_maps_back_to_the_matched_signal_id()
    {
        var earlier = Guid.NewGuid();
        var signal = new SignalForTriage(Guid.NewGuid(), "chat:c-7", "chat", "pat", Now, "#platform", "Body text", [
            new MatchedSignal(earlier, "email:e-3", "email", "Webhook retries", "Excerpt", 0.71, "related", "references INT-112"),
        ]);
        var value = new Classification.Classification(true, SignalType.Bug, Urgency.High, null, "Summary", "email:e-3", [], [], InjectionSuspicion.None);

        var request = TriageMapping.ToRequest(signal, Guid.Empty);
        var fields = TriageMapping.ToFields(value, signal);

        var candidate = Assert.Single(request.Candidates);
        Assert.Equal(("email:e-3", "Excerpt", "references INT-112"), (candidate.Id, candidate.Excerpt, candidate.Evidence));
        Assert.Equal((earlier, "bug", "high", "none"), (fields.DuplicateOf, fields.Type, fields.Urgency, fields.Injection));
        Assert.Null(TriageMapping.Find(signal, "tracker:unknown"));
    }
}
