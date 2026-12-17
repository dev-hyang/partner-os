namespace PartnerOs.Triage.Domain;

/// <summary>An action that does not fit the Candidate's current state (ADR-0019 §3). The API answers 409.</summary>
internal sealed class CandidateActionException(string message) : InvalidOperationException(message);

/// <summary>
/// The review actions (ADR-0019 §3, PRD §5.3). Each checks the state first. Reopen undoes every action except a
/// merge; a merge is undone by splitting the target.
/// </summary>
internal sealed partial class Candidate
{
    public const int MaxDismissReason = 500;

    /// <summary>A snooze whose date has passed counts as open, decided when read (no job).</summary>
    public CandidateState EffectiveState(DateTimeOffset now) =>
        State == CandidateState.Snoozed && SnoozedUntil <= now ? CandidateState.Open : State;

    public void Accept(DateTimeOffset now)
    {
        Require(now, "accept", CandidateState.Open, CandidateState.Snoozed);
        State = CandidateState.Accepted;
        SnoozedUntil = null;
        UpdatedAt = now;
    }

    public void Dismiss(string reason, DateTimeOffset now)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new CandidateActionException("A dismissal needs a reason.");
        }

        Require(now, "dismiss", CandidateState.Open, CandidateState.Snoozed);
        State = CandidateState.Dismissed;
        DismissReason = trimmed.Length > MaxDismissReason ? trimmed[..MaxDismissReason] : trimmed;
        SnoozedUntil = null;
        UpdatedAt = now;
    }

    public void Snooze(DateTimeOffset until, DateTimeOffset now)
    {
        if (until <= now)
        {
            throw new CandidateActionException("Snooze until a date in the future.");
        }

        Require(now, "snooze", CandidateState.Open, CandidateState.Snoozed);
        State = CandidateState.Snoozed;
        SnoozedUntil = until;
        UpdatedAt = now;
    }

    public void Reopen(DateTimeOffset now)
    {
        Require(now, "reopen", CandidateState.Accepted, CandidateState.Dismissed, CandidateState.Snoozed);
        State = CandidateState.Open;
        DismissReason = null;
        SnoozedUntil = null;
        UpdatedAt = now;
    }

    /// <summary>Moves this Candidate's signals to <paramref name="target"/>; the target keeps the highest urgency.</summary>
    public void MergeInto(Candidate target, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Id == Id || target.WorkspaceId != WorkspaceId)
        {
            throw new CandidateActionException("Merge into a different candidate of the same workspace.");
        }

        Require(now, "merge", CandidateState.Open, CandidateState.Snoozed);
        if (target.EffectiveState(now) != CandidateState.Open)
        {
            throw new CandidateActionException($"Merge only into an open candidate; the target is {Lower(target.EffectiveState(now))}.");
        }

        foreach (var signalId in SignalIds)
        {
            target.LinkSignal(signalId, now);
        }

        target.Absorb(PrimaryType, Urgency, now);
        SignalIds = [];
        State = CandidateState.Merged;
        MergedInto = target.Id;
        SnoozedUntil = null;
        UpdatedAt = now;
    }

    /// <summary>Moves the chosen signals to a new open Candidate; at least one signal stays here.</summary>
    /// <param name="outcomes">Type and urgency of every signal of this Candidate, used to recompute both sides.</param>
    public Candidate Split(IReadOnlyCollection<Guid> chosen, IReadOnlyDictionary<Guid, (string? Type, string? Urgency)> outcomes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(outcomes);
        if (State == CandidateState.Merged)
        {
            throw new CandidateActionException("A merged candidate has no signals to split; split its target instead.");
        }

        var moving = chosen.Distinct().ToList();
        if (moving.Count == 0 || moving.Any(id => !SignalIds.Contains(id)))
        {
            throw new CandidateActionException("Choose one or more signals of this candidate.");
        }

        if (moving.Count >= SignalIds.Count)
        {
            throw new CandidateActionException("At least one signal must stay.");
        }

        var split = Open(WorkspaceId, moving, now);
        split.Recompute(moving, outcomes, now);
        Recompute(SignalIds.Except(moving).ToList(), outcomes, now);
        return split;
    }

    private void Recompute(List<Guid> signals, IReadOnlyDictionary<Guid, (string? Type, string? Urgency)> outcomes, DateTimeOffset now)
    {
        SignalIds = signals;
        PrimaryType = null;
        Urgency = null;
        UrgencyRank = 0;
        NeedsHuman = false;
        foreach (var id in signals)
        {
            var (type, urgency) = outcomes.GetValueOrDefault(id);
            Absorb(type, urgency, now);
        }
    }

    /// <summary>
    /// A person's correction (ADR-0019 §5). Type and urgency replace the Candidate's own; a service correction lives on
    /// the correction row only. Either way the row is updated, so the version changes and a stale view gets 409.
    /// </summary>
    public void Correct(string field, string value, DateTimeOffset now)
    {
        Require(now, "correct", CandidateState.Open, CandidateState.Snoozed, CandidateState.Accepted, CandidateState.Dismissed);
        if (field == CorrectionFields.Type)
        {
            PrimaryType = value;
        }
        else if (field == CorrectionFields.Urgency)
        {
            Urgency = value;
            UrgencyRank = Rank(value);
        }

        UpdatedAt = now;
    }

    private void Require(DateTimeOffset now, string action, params CandidateState[] allowed)
    {
        // A snooze that ran out counts as open, but its stored state is still Snoozed: allow both.
        var current = State;
        if (!allowed.Contains(current) && !allowed.Contains(EffectiveState(now)))
        {
            throw new CandidateActionException($"Cannot {action} a {Lower(current)} candidate.");
        }
    }

    internal static string Lower(CandidateState state) => state.ToString().ToLowerInvariant();
}
