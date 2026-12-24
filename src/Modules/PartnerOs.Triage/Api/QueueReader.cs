using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Api;

/// <summary>The read side of the review queue (ADR-0019 §1): list with keyset paging, and one Candidate in full.</summary>
internal sealed class QueueReader(TriageDbContext db, ISignalReader reader, IRedactionMapStore maps, IClock clock)
{
    public async Task<QueuePage> ListAsync(Guid workspaceId, QueueFilter filter, QueueCursor? after, CandidateState state, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var query = InState(db.Candidates.AsNoTracking().Where(c => c.WorkspaceId == workspaceId), state, now);
        query = Filtered(query, workspaceId, filter);
        var newest = filter.Sort == QueueSort.Newest;
        var rows = await (newest ? Newest(query, after) : MostUrgent(query, after)).Take(filter.Take + 1).ToListAsync(ct).ConfigureAwait(false);
        var items = await ItemsAsync(workspaceId, rows.Take(filter.Take).ToList(), ct).ConfigureAwait(false);
        if (rows.Count <= filter.Take)
        {
            return new QueuePage(items, null);
        }

        var last = rows[filter.Take - 1];
        var next = newest ? new QueueCursor(null, items[^1].LatestMessageAt, last.Id) : new QueueCursor(last.UrgencyRank, last.UpdatedAt, last.Id);
        return new QueuePage(items, next.Encode());
    }

    private static IQueryable<Candidate> MostUrgent(IQueryable<Candidate> query, QueueCursor? after)
    {
        if (after is not null)
        {
            query = query.Where(c => c.UrgencyRank < after.Rank
                || (c.UrgencyRank == after.Rank && (c.UpdatedAt < after.At || (c.UpdatedAt == after.At && c.Id.CompareTo(after.Id) < 0))));
        }

        return query.OrderByDescending(c => c.UrgencyRank).ThenByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id);
    }

    /// <summary>By the latest member message, not by <c>UpdatedAt</c>: a first scan updates every Candidate at once.</summary>
    private IQueryable<Candidate> Newest(IQueryable<Candidate> query, QueueCursor? after)
    {
        var timed = query.Select(c => new
        {
            Candidate = c,
            At = db.Classifications.Where(k => c.SignalIds.Contains(k.SignalId)).Max(k => k.ReceivedAt) ?? c.CreatedAt,
        });
        if (after is not null)
        {
            timed = timed.Where(t => t.At < after.At || (t.At == after.At && t.Candidate.Id.CompareTo(after.Id) < 0));
        }

        return timed.OrderByDescending(t => t.At).ThenByDescending(t => t.Candidate.Id).Select(t => t.Candidate);
    }

    /// <summary>Queue rows for Candidates already loaded, in the given order.</summary>
    public async Task<List<QueueItem>> ItemsAsync(Guid workspaceId, IReadOnlyList<Candidate> page, CancellationToken ct)
    {
        var ids = page.SelectMany(c => c.SignalIds).Distinct().ToList();
        var members = await MembersAsync(ids, ct).ConfigureAwait(false);
        var signals = await SignalsAsync(workspaceId, page.Where(c => c.SignalIds.Count > 0).Select(c => c.SignalIds[0]).ToList(), ct).ConfigureAwait(false);
        var names = await Reidentifier.ForWorkspaceAsync(maps, workspaceId, ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        return page.Select(c => QueueProjection.Item(c, members.Where(m => c.SignalIds.Contains(m.SignalId)).ToList(), signals, names, now)).ToList();
    }

    public async Task<CandidateDetail?> FindAsync(Guid workspaceId, Guid candidateId, CancellationToken ct)
    {
        var candidate = await db.Candidates.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId, ct).ConfigureAwait(false);
        if (candidate is null)
        {
            return null;
        }

        var members = await MembersAsync(candidate.SignalIds, ct).ConfigureAwait(false);
        var signals = await SignalsAsync(workspaceId, candidate.SignalIds, ct).ConfigureAwait(false);
        var relations = await db.Relations.AsNoTracking().Where(r => r.CandidateId == candidateId)
            .OrderBy(r => r.Kind).ThenByDescending(r => r.Score).ToListAsync(ct).ConfigureAwait(false);
        var keys = await RelatedKeysAsync(relations, ct).ConfigureAwait(false);
        var names = await Reidentifier.ForWorkspaceAsync(maps, workspaceId, ct).ConfigureAwait(false);
        var corrections = await db.Corrections.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && candidate.SignalIds.Contains(c.SignalId) && c.Field != CorrectionFields.Duplicate)
            .OrderBy(c => c.CorrectedAt)
            .Select(c => new CorrectionView(c.SignalId, c.Field, c.ModelValue, c.CorrectedValue, c.CorrectedAt))
            .ToListAsync(ct).ConfigureAwait(false);

        return new CandidateDetail(
            QueueProjection.Item(candidate, members, signals, names, clock.UtcNow),
            candidate.SignalIds.Select(id => QueueProjection.Signal(id, members.FirstOrDefault(m => m.SignalId == id), signals.GetValueOrDefault(id), names)).ToList(),
            relations.Select(r => QueueProjection.Relation(r, keys, names)).ToList(),
            new CostView(members.Sum(m => m.InputTokens), members.Sum(m => m.OutputTokens), members.Any(m => m.CostUsd is not null) ? members.Sum(m => m.CostUsd ?? 0) : null),
            corrections);
    }

    /// <summary>A snooze whose date has passed is listed as open (ADR-0019 §3: decided when read, no job).</summary>
    internal static IQueryable<Candidate> InState(IQueryable<Candidate> query, CandidateState state, DateTimeOffset now) => state switch
    {
        CandidateState.Open => query.Where(c => c.State == CandidateState.Open || (c.State == CandidateState.Snoozed && c.SnoozedUntil <= now)),
        CandidateState.Snoozed => query.Where(c => c.State == CandidateState.Snoozed && c.SnoozedUntil > now),
        _ => query.Where(c => c.State == state),
    };

    private IQueryable<Candidate> Filtered(IQueryable<Candidate> query, Guid workspaceId, QueueFilter filter)
    {
        if (filter.Type is { } type)
        {
            query = query.Where(c => c.PrimaryType == type);
        }

        if (filter.Urgency is { } urgency)
        {
            query = query.Where(c => c.Urgency == urgency);
        }

        if (filter.NeedsHuman is { } needsHuman)
        {
            query = query.Where(c => c.NeedsHuman == needsHuman);
        }

        if (filter.Source is { } source)
        {
            query = query.Where(c => db.Classifications.Any(k => k.WorkspaceId == workspaceId && k.Source == source && c.SignalIds.Contains(k.SignalId)));
        }

        return query;
    }

    private async Task<List<SignalClassification>> MembersAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.Classifications.AsNoTracking().Where(k => ids.Contains(k.SignalId)).ToListAsync(ct).ConfigureAwait(false);

    private async Task<Dictionary<Guid, SignalForTriage>> SignalsAsync(Guid workspaceId, List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : (await reader.ReadAsync(workspaceId, ids, ct).ConfigureAwait(false)).ToDictionary(s => s.SignalId);

    private async Task<Dictionary<Guid, string>> RelatedKeysAsync(IReadOnlyList<Relation> relations, CancellationToken ct)
    {
        var ids = relations.Select(r => r.RelatedRef.StartsWith("signal:", StringComparison.Ordinal) && Guid.TryParse(r.RelatedRef.AsSpan(7), out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToList();
        var rows = await db.Classifications.AsNoTracking().Where(k => ids.Contains(k.SignalId) && k.SignalKey != null)
            .Select(k => new { k.SignalId, k.SignalKey }).ToListAsync(ct).ConfigureAwait(false);
        return rows.ToDictionary(r => r.SignalId, r => r.SignalKey!);
    }
}
