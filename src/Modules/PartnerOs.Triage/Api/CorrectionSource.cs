using Microsoft.EntityFrameworkCore;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Api;

/// <summary>A workspace's corrections as labeled examples, oldest first (ADR-0019 §5). Keys and codes only.</summary>
internal sealed class CorrectionSource(TriageDbContext db) : ICorrectionSource
{
    public async Task<IReadOnlyList<CorrectionExample>> ReadAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await db.Corrections.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId)
            .OrderBy(c => c.CorrectedAt).ThenBy(c => c.Id)
            .Select(c => new CorrectionExample(c.SignalKey, c.Source, c.Field, c.ModelValue, c.CorrectedValue, c.Model, c.PromptVersion, c.CorrectedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
