using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Triage.Classification;
using ClassificationValue = PartnerOs.Triage.Classification.Classification;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Pipeline;

/// <summary>What grouping one signal did.</summary>
internal enum GroupOutcome
{
    /// <summary>Not a request: no Candidate.</summary>
    None,
    Opened,
    Linked,

    /// <summary>The signal was already in a Candidate (for example pulled in as a duplicate target).</summary>
    Updated,
}

/// <summary>
/// Group (PRD S1 §5.2 step 6, ADR-0017 §7): a duplicate joins the Candidate that holds its target, anything else opens
/// its own; related signals and dependency hints become Relations. Changes are tracked, not saved: the caller saves
/// them with the classification in one transaction.
/// </summary>
internal sealed class CandidateGrouper(TriageDbContext db)
{
    /// <param name="value">The validated classification; null when the signal went to needs_human.</param>
    public async Task<GroupOutcome> GroupAsync(
        Guid workspace, SignalForTriage signal, ClassificationValue? value, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);
        var own = await HoldingAsync(workspace, signal.SignalId, cancellationToken).ConfigureAwait(false);
        if (value is not null && (!value.IsRequest || value.Type == SignalType.Noise) && own is null)
        {
            return GroupOutcome.None;
        }

        var target = value is null ? null : TriageMapping.Find(signal, value.DuplicateOf);
        var (candidate, outcome) = await PlaceAsync(workspace, signal.SignalId, own, target, now, cancellationToken).ConfigureAwait(false);
        candidate.Absorb(value is null ? null : TriageMapping.Code(value.Type), value is null ? null : TriageMapping.Code(value.Urgency), now);
        if (value is not null)
        {
            await RelateAsync(candidate, signal, value, target, now, cancellationToken).ConfigureAwait(false);
        }

        return outcome;
    }

    private async Task<(Candidate Candidate, GroupOutcome Outcome)> PlaceAsync(
        Guid workspace, Guid signalId, Candidate? own, MatchedSignal? target, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (own is not null)
        {
            return (own, GroupOutcome.Updated);
        }

        if (target is not null)
        {
            var holder = await HoldingAsync(workspace, target.SignalId, cancellationToken).ConfigureAwait(false);
            if (holder is not null)
            {
                holder.LinkSignal(signalId, now);
                return (holder, GroupOutcome.Linked);
            }
        }

        // A target not grouped yet (still pending, or judged noise) joins this Candidate, so it is never shown twice.
        var ids = target is null ? new[] { signalId } : new[] { target.SignalId, signalId };
        var opened = Candidate.Open(workspace, ids, now);
        db.Candidates.Add(opened);
        return (opened, GroupOutcome.Opened);
    }

    private async Task RelateAsync(
        Candidate candidate, SignalForTriage signal, ClassificationValue value, MatchedSignal? target, DateTimeOffset now, CancellationToken ct)
    {
        if (target is not null)
        {
            await AddAsync(candidate, Relation.SignalRef(target.SignalId), RelationKind.Duplicate, target.Score, target.Evidence, now, ct).ConfigureAwait(false);
        }

        foreach (var related in value.Related.Select(key => TriageMapping.Find(signal, key)).OfType<MatchedSignal>())
        {
            if (!candidate.SignalIds.Contains(related.SignalId))
            {
                await AddAsync(candidate, Relation.SignalRef(related.SignalId), RelationKind.Related, related.Score, related.Evidence, now, ct)
                    .ConfigureAwait(false);
            }
        }

        foreach (var hint in value.Dependencies)
        {
            var kind = hint.Direction == DependencyDirection.Upstream ? RelationKind.Upstream : RelationKind.Downstream;
            await AddAsync(candidate, Relation.ServiceRef(hint.Service), kind, null, $"{hint.Contract}: {hint.Reason}", now, ct).ConfigureAwait(false);
        }
    }

    /// <summary>One relation per (candidate, kind, ref): a re-run or a second member signal adds nothing twice.</summary>
    private async Task AddAsync(
        Candidate candidate, string relatedRef, RelationKind kind, double? score, string? evidence, DateTimeOffset now, CancellationToken ct)
    {
        bool Same(Relation r) => r.CandidateId == candidate.Id && r.Kind == kind && r.RelatedRef == relatedRef;
        var exists = db.Relations.Local.Any(Same)
            || await db.Relations.AnyAsync(r => r.CandidateId == candidate.Id && r.Kind == kind && r.RelatedRef == relatedRef, ct).ConfigureAwait(false);
        if (!exists)
        {
            db.Relations.Add(Relation.Create(candidate.WorkspaceId, candidate.Id, relatedRef, kind, score, evidence, now));
        }
    }

    /// <summary>The Candidate that holds a signal: tracked first (opened earlier in this call), then stored.</summary>
    private async Task<Candidate?> HoldingAsync(Guid workspace, Guid signalId, CancellationToken cancellationToken) =>
        db.Candidates.Local.FirstOrDefault(c => c.WorkspaceId == workspace && c.SignalIds.Contains(signalId))
        ?? await db.Candidates
            .Where(c => c.WorkspaceId == workspace && c.SignalIds.Contains(signalId))
            .OrderBy(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
}
