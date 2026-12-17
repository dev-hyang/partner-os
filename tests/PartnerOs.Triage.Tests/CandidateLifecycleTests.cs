using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Tests;

/// <summary>The review actions on a Candidate (ADR-0019 §3 and its merge notes, PRD §5.3, US-5).</summary>
public sealed class CandidateLifecycleTests
{
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Accept_dismiss_and_snooze_leave_open_and_reopen_brings_each_back()
    {
        var accepted = Opened();
        accepted.Accept(Now);
        var dismissed = Opened();
        dismissed.Dismiss("  not ours  ", Now);
        var snoozed = Opened();
        snoozed.Snooze(Now.AddDays(2), Now);

        Assert.Equal(
            (CandidateState.Accepted, CandidateState.Dismissed, CandidateState.Snoozed),
            (accepted.State, dismissed.State, snoozed.State));
        Assert.Equal("not ours", dismissed.DismissReason);
        foreach (var candidate in new[] { accepted, dismissed, snoozed })
        {
            candidate.Reopen(Now.AddHours(1));
            Assert.Equal((CandidateState.Open, null, null), (candidate.State, candidate.DismissReason, candidate.SnoozedUntil));
        }
    }

    [Fact]
    public void An_action_that_does_not_fit_the_state_is_refused()
    {
        var accepted = Opened();
        accepted.Accept(Now);

        Assert.Throws<CandidateActionException>(() => accepted.Accept(Now));
        Assert.Throws<CandidateActionException>(() => accepted.Dismiss("dup", Now));
        Assert.Throws<CandidateActionException>(() => Opened().Reopen(Now));
        Assert.Throws<CandidateActionException>(() => Opened().Dismiss(" ", Now));
        Assert.Throws<CandidateActionException>(() => Opened().Snooze(Now, Now));
    }

    [Fact]
    public void A_snooze_that_ran_out_reads_as_open_and_can_be_accepted()
    {
        var candidate = Opened();
        candidate.Snooze(Now.AddHours(1), Now);

        Assert.Equal(CandidateState.Snoozed, candidate.EffectiveState(Now.AddMinutes(59)));
        Assert.Equal(CandidateState.Open, candidate.EffectiveState(Now.AddHours(1)));
        candidate.Accept(Now.AddHours(2));
        Assert.Equal((CandidateState.Accepted, null), (candidate.State, candidate.SnoozedUntil));
    }

    [Fact]
    public void Merge_moves_the_signals_and_the_target_keeps_the_highest_urgency()
    {
        var source = Opened(type: "bug", urgency: "high");
        var target = Opened(type: "bug", urgency: "normal");
        var moved = source.SignalIds.ToList();

        source.MergeInto(target, Now);

        Assert.Equal((CandidateState.Merged, target.Id), (source.State, source.MergedInto));
        Assert.Empty(source.SignalIds);
        Assert.True(moved.All(target.SignalIds.Contains));
        Assert.Equal(("high", 3), (target.Urgency, target.UrgencyRank));
    }

    [Fact]
    public void Merge_needs_a_different_open_target_and_reopen_does_not_undo_it()
    {
        var source = Opened();
        var accepted = Opened();
        accepted.Accept(Now);

        Assert.Throws<CandidateActionException>(() => source.MergeInto(source, Now));
        Assert.Throws<CandidateActionException>(() => source.MergeInto(accepted, Now));
        source.MergeInto(Opened(), Now);
        Assert.Throws<CandidateActionException>(() => source.Reopen(Now));
    }

    [Fact]
    public void Split_moves_the_chosen_signals_and_recomputes_both_sides()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var candidate = Candidate.Open(Workspace, [a, b, c], Now);
        var outcomes = new Dictionary<Guid, (string?, string?)> { [a] = ("bug", "normal"), [b] = ("feature", "critical"), [c] = (null, null) };
        foreach (var (type, urgency) in outcomes.Values)
        {
            candidate.Absorb(type, urgency, Now);
        }

        var split = candidate.Split([b, c], outcomes, Now);

        Assert.Equal([a], candidate.SignalIds);
        Assert.Equal(("bug", "normal"), (candidate.PrimaryType, candidate.Urgency));
        Assert.Equal((CandidateState.Open, "feature", "critical", false), (split.State, split.PrimaryType, split.Urgency, split.NeedsHuman));
        Assert.Equal([b, c], split.SignalIds);
    }

    [Fact]
    public void Split_keeps_at_least_one_signal_and_takes_only_members()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var candidate = Candidate.Open(Workspace, [a, b], Now);
        var none = new Dictionary<Guid, (string?, string?)>();

        Assert.Throws<CandidateActionException>(() => candidate.Split([a, b], none, Now));
        Assert.Throws<CandidateActionException>(() => candidate.Split([], none, Now));
        Assert.Throws<CandidateActionException>(() => candidate.Split([Guid.NewGuid()], none, Now));
    }

    private static Candidate Opened(string type = "bug", string urgency = "normal")
    {
        var candidate = Candidate.Open(Workspace, [Guid.NewGuid()], Now);
        candidate.Absorb(type, urgency, Now);
        return candidate;
    }

    [Fact]
    public void A_correction_sets_type_or_urgency_and_is_refused_on_a_merged_candidate()
    {
        var now = DateTimeOffset.UnixEpoch;
        var target = Candidate.Open(Guid.Empty, [Guid.NewGuid()], now);
        var candidate = Candidate.Open(Guid.Empty, [Guid.NewGuid()], now);
        candidate.Absorb("bug", "low", now);

        candidate.Correct("urgency", "high", now.AddMinutes(1));
        candidate.Correct("type", "incident", now.AddMinutes(1));
        var corrected = (candidate.PrimaryType, candidate.Urgency, candidate.UrgencyRank, candidate.UpdatedAt);
        candidate.MergeInto(target, now.AddMinutes(2));

        Assert.Equal(("incident", "high", 3, now.AddMinutes(1)), corrected);
        Assert.Throws<CandidateActionException>(() => candidate.Correct("type", "bug", now.AddMinutes(3)));
        Assert.Null(CorrectionFields.Problem("service", "billing-service"));
        Assert.NotNull(CorrectionFields.Problem("service", "Billing Service"));
        Assert.NotNull(CorrectionFields.Problem("urgency", "urgent"));
        Assert.NotNull(CorrectionFields.Problem("duplicate", "none"));
    }
}
