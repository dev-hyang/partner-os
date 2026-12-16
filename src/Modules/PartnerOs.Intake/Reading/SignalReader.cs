using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Persistence;

namespace PartnerOs.Intake.Reading;

/// <summary>Stored kept signals with the candidates the scan proposed for them (ADR-0017 §2).</summary>
internal sealed class SignalReader(IntakeDbContext db) : ISignalReader
{
    public async Task<IReadOnlyList<SignalForTriage>> ReadAsync(
        Guid workspaceId, IReadOnlyCollection<Guid> signalIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signalIds);
        if (signalIds.Count == 0)
        {
            return [];
        }

        var ids = signalIds.Distinct().ToList();
        var signals = await db.Signals.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && ids.Contains(s.Id) && s.FilterDecision == FilterDecisions.Keep)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var matches = await db.SignalMatches.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && ids.Contains(m.SignalId))
            .Join(db.Signals, m => m.MatchedSignalId, s => s.Id, (m, s) => new
            {
                m.SignalId, m.MatchedSignalId, m.Score, m.Kind, m.Evidence, m.Rank, s.Source, s.SourceId, s.Title, s.Body,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var bySignal = matches
            .GroupBy(m => m.SignalId)
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.Rank).Select(m => new MatchedSignal(
                m.MatchedSignalId, $"{m.Source}:{m.SourceId}", m.Source, m.Title, Excerpt(m.Body), m.Score, m.Kind, m.Evidence))
                .ToList());
        var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return signals
            .OrderBy(s => order[s.Id])
            .Select(s => new SignalForTriage(
                s.Id, $"{s.Source}:{s.SourceId}", s.Source, s.Author, s.ReceivedAt, s.Title, s.Body,
                bySignal.TryGetValue(s.Id, out var candidates) ? candidates : []))
            .ToList();
    }

    private static string Excerpt(string body) =>
        body.Length > MatchedSignal.MaxExcerpt ? body[..MatchedSignal.MaxExcerpt] : body;
}
