using Microsoft.EntityFrameworkCore;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Api;

/// <summary>
/// Adds correction rows to the pending unit of work (ADR-0019 §5); the caller saves them with the action. Merge and
/// split are the person's verdict on duplicate links, so they leave one row per moved signal.
/// </summary>
internal sealed class CorrectionLog(TriageDbContext db)
{
    /// <summary>Each signal is the same need as <paramref name="sameAs"/>, or (null) a need of its own.</summary>
    public async Task AddDuplicateAsync(Guid candidateId, IReadOnlyCollection<Guid> signals, Guid? sameAs, string user, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await db.Classifications.AsNoTracking().Where(k => signals.Contains(k.SignalId)).ToListAsync(ct).ConfigureAwait(false);
        var linked = rows.Select(r => r.DuplicateOf).OfType<Guid>().Append(sameAs ?? Guid.Empty).ToList();
        var keys = await db.Classifications.AsNoTracking().Where(k => linked.Contains(k.SignalId))
            .ToDictionaryAsync(k => k.SignalId, k => k.SignalKey ?? k.SignalId.ToString(), ct).ConfigureAwait(false);
        var corrected = sameAs is { } target ? keys.GetValueOrDefault(target, target.ToString()) : CorrectionFields.None;
        foreach (var row in rows)
        {
            var model = row.DuplicateOf is { } of ? keys.GetValueOrDefault(of, of.ToString()) : null;
            db.Corrections.Add(Correction.Record(candidateId, row, CorrectionFields.Duplicate, model, corrected, user, now));
        }
    }

    /// <summary>The correction of one field; null when the signal has no classification in this workspace.</summary>
    public async Task<Correction?> AddFieldAsync(
        Guid workspaceId, Guid candidateId, Guid signalId, string field, string value, string user, DateTimeOffset now, CancellationToken ct)
    {
        var signal = await db.Classifications.AsNoTracking()
            .FirstOrDefaultAsync(k => k.WorkspaceId == workspaceId && k.SignalId == signalId, ct).ConfigureAwait(false);
        if (signal is null)
        {
            return null;
        }

        var correction = Correction.Record(candidateId, signal, field, CorrectionFields.ModelValue(signal, field), value, user, now);
        db.Corrections.Add(correction);
        return correction;
    }
}
