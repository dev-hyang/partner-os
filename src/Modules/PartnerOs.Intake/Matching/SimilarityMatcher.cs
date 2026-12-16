namespace PartnerOs.Intake.Matching;

/// <summary>A stored or in-batch embedding that a new signal can be compared with.</summary>
/// <param name="Key">"&lt;source&gt;:&lt;sourceId&gt;", used by the eval runner and in events.</param>
internal sealed record IndexedVector(Guid SignalId, string Key, float[] Vector, ReferenceSet? References = null)
{
    public ReferenceSet Refs => References ?? ReferenceSet.None;
}

internal enum MatchKind
{
    Duplicate,
    Related,
}

/// <param name="Evidence">Why the link exists when references prove it (ADR-0008 §3); null for similarity alone.</param>
internal sealed record SignalMatch(Guid SignalId, string Key, double Score, MatchKind Kind, string? Evidence = null);

/// <summary>Thresholds for the embed-and-match step (section "Intake:Matching").</summary>
internal sealed class MatchingOptions
{
    /// <summary>Cosine similarity at or above which two signals count as the same need.</summary>
    public double DuplicateThreshold { get; set; } = 0.6;

    /// <summary>Cosine similarity at or above which a signal is listed as related.</summary>
    public double RelatedThreshold { get; set; } = 0.35;

    public int TopK { get; set; } = 5;
}

/// <summary>
/// Labels a shortlist of candidates as duplicate or related. Links proven by explicit references come first and
/// always count (ADR-0008 §3); the rest are scored by cosine similarity. The shortlist comes from an
/// <see cref="ICandidateIndex"/> (pgvector in a scan, memory in the eval), so both label the same way. The
/// classifier makes the final duplicate decision in a later step; this only proposes candidates.
/// </summary>
internal sealed class SimilarityMatcher(MatchingOptions options)
{
    /// <summary>How many nearest candidates an index returns for scoring: a margin over <see cref="MatchingOptions.TopK"/>.</summary>
    public int ShortlistSize => Math.Max(1, options.TopK) * 4;

    public IReadOnlyList<SignalMatch> FindMatches(float[] vector, IEnumerable<IndexedVector> candidates) =>
        FindMatches(vector, ReferenceSet.None, candidates);

    public IReadOnlyList<SignalMatch> FindMatches(float[] vector, ReferenceSet references, IEnumerable<IndexedVector> candidates)
    {
        ArgumentNullException.ThrowIfNull(vector);
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(candidates);
        var scored = candidates
            .DistinctBy(c => c.SignalId)
            .Select(c => Score(vector, references, c))
            .OfType<SignalMatch>()
            .ToList();
        var linked = scored.Where(m => m.Evidence is not null).OrderByDescending(m => m.Score).ThenBy(m => m.Key, StringComparer.Ordinal);
        var similar = scored.Where(m => m.Evidence is null).OrderByDescending(m => m.Score).ThenBy(m => m.Key, StringComparer.Ordinal);
        var linkedList = linked.ToList();
        return linkedList.Concat(similar.Take(Math.Max(0, options.TopK - linkedList.Count))).ToList();
    }

    private SignalMatch? Score(float[] vector, ReferenceSet references, IndexedVector candidate)
    {
        var raw = Cosine(vector, candidate.Vector);
        var score = Math.Round(raw, 4);
        var similarityKind = raw >= options.DuplicateThreshold ? MatchKind.Duplicate : MatchKind.Related;
        var link = SignalReferences.Link(references, candidate.Refs);
        if (link is not null)
        {
            var kind = link.Overrides ? link.Kind : Stronger(link.Kind, similarityKind);
            return new SignalMatch(candidate.SignalId, candidate.Key, score, kind, link.Evidence);
        }

        return raw >= options.RelatedThreshold ? new SignalMatch(candidate.SignalId, candidate.Key, score, similarityKind) : null;
    }

    private static MatchKind Stronger(MatchKind a, MatchKind b) =>
        a == MatchKind.Duplicate || b == MatchKind.Duplicate ? MatchKind.Duplicate : MatchKind.Related;

    internal static double Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length)
        {
            return 0;
        }

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
