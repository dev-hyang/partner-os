using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using PartnerOs.Intake.Persistence;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// Where the embed-and-match step finds earlier signals to compare with. Candidates are only a shortlist: the
/// <see cref="SimilarityMatcher"/> scores them the same way whichever index produced them.
/// </summary>
internal interface ICandidateIndex
{
    Task<IReadOnlyList<IndexedVector>> NearestAsync(float[] vector, int count, CancellationToken cancellationToken);

    /// <summary>Makes a signal of the current batch a candidate for the signals after it.</summary>
    void Add(IndexedVector vector);
}

/// <summary>Everything in memory; used by the eval runner and for small batches.</summary>
internal sealed class InMemoryCandidateIndex : ICandidateIndex
{
    private readonly List<IndexedVector> vectors = [];

    public IReadOnlyList<IndexedVector> Vectors => vectors;

    public Task<IReadOnlyList<IndexedVector>> NearestAsync(float[] vector, int count, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<IndexedVector>>(
            vectors.OrderByDescending(v => SimilarityMatcher.Cosine(vector, v.Vector)).Take(count).ToList());

    public void Add(IndexedVector vector) => vectors.Add(vector);
}

/// <summary>
/// Stored signals through the pgvector HNSW index (ADR-0008 §1), filtered by workspace and model, plus the signals
/// of the batch that are not saved yet.
/// </summary>
internal sealed class PgvectorCandidateIndex(IntakeDbContext db, Guid workspaceId, string model) : ICandidateIndex
{
    private readonly InMemoryCandidateIndex pending = new();

    public async Task<IReadOnlyList<IndexedVector>> NearestAsync(float[] vector, int count, CancellationToken cancellationToken)
    {
        var query = new Vector(vector);
        var stored = await db.SignalEmbeddings.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && e.Model == model)
            .OrderBy(e => e.Embedding.CosineDistance(query))
            .Take(count)
            .Join(db.Signals, e => e.SignalId, s => s.Id, (e, s) => new { e.SignalId, s.Source, s.SourceId, e.Embedding })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var fromBatch = await pending.NearestAsync(vector, count, cancellationToken).ConfigureAwait(false);
        return stored
            .Select(r => new IndexedVector(r.SignalId, $"{r.Source}:{r.SourceId}", r.Embedding.ToArray()))
            .Concat(fromBatch)
            .ToList();
    }

    public void Add(IndexedVector vector) => pending.Add(vector);
}
