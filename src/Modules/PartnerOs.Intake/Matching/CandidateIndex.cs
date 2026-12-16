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

    /// <summary>Earlier signals that share an explicit reference (ADR-0008 §3) or an identifier token (§2) with
    /// these, however far apart their embeddings are.</summary>
    Task<IReadOnlyList<IndexedVector>> ReferencingAsync(ReferenceSet references, CancellationToken cancellationToken);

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

    public Task<IReadOnlyList<IndexedVector>> ReferencingAsync(ReferenceSet references, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<IndexedVector>>(
            vectors.Where(v => SignalReferences.Link(references, v.Refs) is not null
                || SignalReferences.SharedIdentifier(references, v.Refs) is not null).ToList());

    public void Add(IndexedVector vector) => vectors.Add(vector);
}

/// <summary>
/// Stored signals through the pgvector HNSW index (ADR-0008 §1), filtered by workspace and model, plus the signals
/// of the batch that are not saved yet.
/// </summary>
internal sealed class PgvectorCandidateIndex(IntakeDbContext db, Guid workspaceId, string model) : ICandidateIndex
{
    /// <summary>A bound on reference links per signal, so a key named everywhere cannot flood the shortlist.</summary>
    private const int MaxReferenced = 20;

    private readonly InMemoryCandidateIndex pending = new();

    public async Task<IReadOnlyList<IndexedVector>> NearestAsync(float[] vector, int count, CancellationToken cancellationToken)
    {
        var query = new Vector(vector);
        var stored = await db.SignalEmbeddings.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && e.Model == model)
            .OrderBy(e => e.Embedding.CosineDistance(query))
            .Take(count)
            .Join(db.Signals, e => e.SignalId, s => s.Id, (e, s) => new StoredCandidate(
                e.SignalId, s.Source, s.SourceId, e.Embedding, s.OwnReferences, s.MentionedReferences, s.IdentifierTokens))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var fromBatch = await pending.NearestAsync(vector, count, cancellationToken).ConfigureAwait(false);
        return stored.Select(ToIndexed).Concat(fromBatch).ToList();
    }

    public async Task<IReadOnlyList<IndexedVector>> ReferencingAsync(ReferenceSet references, CancellationToken cancellationToken)
    {
        var all = references.All.ToList();
        var ids = references.Ids.Select(IdentifierTokens.Key).ToList();
        var fromBatch = await pending.ReferencingAsync(references, cancellationToken).ConfigureAwait(false);
        if (all.Count == 0 && ids.Count == 0)
        {
            return fromBatch;
        }

        // Array overlap (&&) on GIN-indexed text[] columns; only signals embedded with this model are candidates.
        var stored = await db.SignalEmbeddings.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && e.Model == model)
            .Join(db.Signals, e => e.SignalId, s => s.Id, (e, s) => new { e, s })
            .Where(x => x.s.OwnReferences.Any(r => all.Contains(r)) || x.s.MentionedReferences.Any(r => all.Contains(r))
                || x.s.IdentifierTokens.Any(r => ids.Contains(r)))
            .Take(MaxReferenced)
            .Select(x => new StoredCandidate(
                x.e.SignalId, x.s.Source, x.s.SourceId, x.e.Embedding, x.s.OwnReferences, x.s.MentionedReferences, x.s.IdentifierTokens))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return stored.Select(ToIndexed).Concat(fromBatch).ToList();
    }

    public void Add(IndexedVector vector) => pending.Add(vector);

    private static IndexedVector ToIndexed(StoredCandidate c) =>
        new(c.SignalId, $"{c.Source}:{c.SourceId}", c.Embedding.ToArray(), new ReferenceSet(c.Own, c.Mentioned, c.Identifiers));

    private sealed record StoredCandidate(
        Guid SignalId, string Source, string SourceId, Vector Embedding, List<string> Own, List<string> Mentioned,
        List<string> Identifiers);
}
