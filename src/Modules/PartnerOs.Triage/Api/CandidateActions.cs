using Microsoft.EntityFrameworkCore;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Api;

/// <summary>
/// The review actions (ADR-0019 §3–4). Each loads the Candidate, refuses a stale version, applies the domain method,
/// and saves the change with its audit request in one transaction; the outbox delivers the audit row.
/// </summary>
internal sealed class CandidateActions(TriageDbContext db, IntegrationEventRegistry events, IClock clock, CorrectionLog corrections)
{
    public Task<ActionOutcome> AcceptAsync(ActionContext context, Guid id, uint version, CancellationToken ct) =>
        ChangeAsync(context, id, version, "accept", (c, now) => c.Accept(now), ct);

    /// <summary>Accept as part of a batch: same change, audited as candidate.batch_accept (ADR-0019 §6).</summary>
    public Task<ActionOutcome> BatchAcceptAsync(ActionContext context, Guid id, uint version, CancellationToken ct) =>
        ChangeAsync(context, id, version, "batch_accept", (c, now) => c.Accept(now), ct);

    public Task<ActionOutcome> DismissAsync(ActionContext context, Guid id, uint version, string reason, CancellationToken ct) =>
        ChangeAsync(context, id, version, "dismiss", (c, now) => c.Dismiss(reason, now), ct);

    public Task<ActionOutcome> SnoozeAsync(ActionContext context, Guid id, uint version, DateTimeOffset until, CancellationToken ct) =>
        ChangeAsync(context, id, version, "snooze", (c, now) => c.Snooze(until, now), ct);

    public Task<ActionOutcome> ReopenAsync(ActionContext context, Guid id, uint version, CancellationToken ct) =>
        ChangeAsync(context, id, version, "reopen", (c, now) => c.Reopen(now), ct);

    public async Task<ActionOutcome> MergeAsync(ActionContext context, Guid id, MergeRequest request, CancellationToken ct)
    {
        var (source, failure) = await LoadAsync(context, id, request.Version, ct).ConfigureAwait(false);
        var (target, targetFailure) = await LoadAsync(context, request.TargetId, request.TargetVersion, ct).ConfigureAwait(false);
        if (source is null || target is null)
        {
            return failure ?? targetFailure!;
        }

        var now = clock.UtcNow;
        var (sourceBefore, targetBefore) = (ActionAudit.Snapshot(source), ActionAudit.Snapshot(target));
        var moved = source.SignalIds.ToList();
        try
        {
            source.MergeInto(target, now);
        }
        catch (CandidateActionException ex)
        {
            return ActionOutcome.Refused(ex.Message);
        }

        await corrections.AddDuplicateAsync(target.Id, moved, target.SignalIds[0], context.UserId, now, ct).ConfigureAwait(false);

        await MoveRelationsAsync(source, target, ct).ConfigureAwait(false);
        db.AddIntegrationEvent(events, ActionAudit.Request(context, "merge", target.Id, targetBefore, ActionAudit.Snapshot(target), now));
        return await SaveAsync(context, "merge", source, sourceBefore, null, now, null, ct).ConfigureAwait(false);
    }

    public async Task<ActionOutcome> SplitAsync(ActionContext context, Guid id, uint version, IReadOnlyList<Guid> signalIds, CancellationToken ct)
    {
        var (candidate, failure) = await LoadAsync(context, id, version, ct).ConfigureAwait(false);
        if (candidate is null)
        {
            return failure!;
        }

        var members = candidate.SignalIds;
        var outcomes = await db.Classifications.AsNoTracking().Where(k => members.Contains(k.SignalId))
            .ToDictionaryAsync(k => k.SignalId, k => (k.Type, k.Urgency), ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        var before = ActionAudit.Snapshot(candidate);
        Candidate split;
        try
        {
            split = candidate.Split(signalIds, outcomes, now);
        }
        catch (CandidateActionException ex)
        {
            return ActionOutcome.Refused(ex.Message);
        }

        db.Candidates.Add(split);
        await corrections.AddDuplicateAsync(split.Id, split.SignalIds, null, context.UserId, now, ct).ConfigureAwait(false);
        db.AddIntegrationEvent(events, ActionAudit.Request(context, "split", split.Id, [], ActionAudit.Snapshot(split), now));
        return await SaveAsync(context, "split", candidate, before, split.Id, now, null, ct).ConfigureAwait(false);
    }

    /// <summary>Corrects one field of one member signal (ADR-0019 §5); the field and value are validated by the endpoint.</summary>
    public async Task<ActionOutcome> CorrectAsync(ActionContext context, Guid id, CorrectRequest request, CancellationToken ct)
    {
        var (candidate, failure) = await LoadAsync(context, id, request.Version, ct).ConfigureAwait(false);
        if (candidate is null)
        {
            return failure!;
        }

        if (!candidate.SignalIds.Contains(request.SignalId))
        {
            return ActionOutcome.Refused("That signal is not part of this candidate.");
        }

        var now = clock.UtcNow;
        var before = ActionAudit.Snapshot(candidate);
        try
        {
            candidate.Correct(request.Field, request.Value, now);
        }
        catch (CandidateActionException ex)
        {
            return ActionOutcome.Refused(ex.Message);
        }

        var row = await corrections.AddFieldAsync(context.WorkspaceId, id, request.SignalId, request.Field, request.Value, context.UserId, now, ct)
            .ConfigureAwait(false);
        if (row is null)
        {
            return ActionOutcome.Refused("That signal has no classification to correct.");
        }

        // The audit names the signal by id and holds codes only (ADR-0019 cond. 3).
        var key = $"{request.Field}@{request.SignalId}";
        before[key] = row.ModelValue;
        var after = ActionAudit.Snapshot(candidate);
        after[key] = row.CorrectedValue;
        return await SaveAsync(context, "correct", candidate, before, null, now, after, ct).ConfigureAwait(false);
    }

    private async Task<ActionOutcome> ChangeAsync(
        ActionContext context, Guid id, uint version, string action, Action<Candidate, DateTimeOffset> change, CancellationToken ct)
    {
        var (candidate, failure) = await LoadAsync(context, id, version, ct).ConfigureAwait(false);
        if (candidate is null)
        {
            return failure!;
        }

        var now = clock.UtcNow;
        var before = ActionAudit.Snapshot(candidate);
        try
        {
            change(candidate, now);
        }
        catch (CandidateActionException ex)
        {
            return ActionOutcome.Refused(ex.Message);
        }

        return await SaveAsync(context, action, candidate, before, null, now, null, ct).ConfigureAwait(false);
    }

    private async Task<(Candidate? Candidate, ActionOutcome? Failure)> LoadAsync(ActionContext context, Guid id, uint version, CancellationToken ct)
    {
        var candidate = await db.Candidates.FirstOrDefaultAsync(c => c.WorkspaceId == context.WorkspaceId && c.Id == id, ct).ConfigureAwait(false);
        return candidate is null ? (null, ActionOutcome.NotFound)
            : candidate.Version != version ? (null, ActionOutcome.Stale)
            : (candidate, null);
    }

    private async Task<ActionOutcome> SaveAsync(
        ActionContext context, string action, Candidate candidate, Dictionary<string, object?> before, Guid? created, DateTimeOffset now,
        Dictionary<string, object?>? after, CancellationToken ct)
    {
        db.AddIntegrationEvent(events, ActionAudit.Request(context, action, candidate.Id, before, after ?? ActionAudit.Snapshot(candidate), now));
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone (a person or a scan) changed it between our read and our write: the xmin check caught it.
            return ActionOutcome.Stale;
        }

        var state = Candidate.Lower(candidate.EffectiveState(now));
        return new ActionOutcome(ActionStatus.Done, new ActionResponse(candidate.Id, state, candidate.Version, created));
    }

    /// <summary>The source's relations move to the target; one that would point at the target's own signals is dropped.</summary>
    private async Task MoveRelationsAsync(Candidate source, Candidate target, CancellationToken ct)
    {
        var rows = await db.Relations.Where(r => r.CandidateId == source.Id || r.CandidateId == target.Id).ToListAsync(ct).ConfigureAwait(false);
        var own = target.SignalIds.Select(Relation.SignalRef).ToHashSet(StringComparer.Ordinal);
        var kept = new HashSet<(RelationKind, string)>();
        foreach (var relation in rows.OrderBy(r => r.CandidateId == target.Id ? 0 : 1))
        {
            if (own.Contains(relation.RelatedRef) || !kept.Add((relation.Kind, relation.RelatedRef)))
            {
                db.Relations.Remove(relation);
            }
            else if (relation.CandidateId != target.Id)
            {
                relation.MoveTo(target.Id);
            }
        }
    }
}
