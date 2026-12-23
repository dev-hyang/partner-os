using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;

namespace PartnerOs.Scheduling.Runs;

internal sealed class SourceScans(SchedulingDbContext db, ISourceScanner scanner) : ISourceScans
{
    public IReadOnlyList<string> Sources => scanner.Sources.Order(StringComparer.Ordinal).ToList();

    public async Task<IReadOnlyDictionary<string, SourceLastScan>> LatestAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var rows = await db.RunSources.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && s.Status != ScanRunSourceStatus.Skipped)
            .Join(db.Runs, s => s.RunId, r => r.Id, (s, r) => new { s.Source, s.Status, s.RunId, r.StartedAt })
            .GroupBy(s => s.Source)
            .Select(g => g.OrderByDescending(s => s.StartedAt).First())
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(
            r => r.Source, r => new SourceLastScan(r.RunId, r.Status.ToString().ToLowerInvariant(), r.StartedAt), StringComparer.Ordinal);
    }
}
