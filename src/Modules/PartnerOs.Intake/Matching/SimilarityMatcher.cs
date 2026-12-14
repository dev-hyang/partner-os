namespace PartnerOs.Intake.Matching;

/// <summary>A stored or in-batch embedding that a new signal can be compared with.</summary>
/// <param name="Key">"&lt;source&gt;:&lt;sourceId&gt;", used by the eval runner and in events.</param>
internal sealed record IndexedVector(Guid SignalId, string Key, float[] Vector);

internal enum MatchKind
{
    Duplicate,
    Related,
}

internal sealed record SignalMatch(Guid SignalId, string Key, double Score, MatchKind Kind);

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
/// Scores a shortlist of candidates by cosine similarity and labels each as duplicate or related. The shortlist
/// comes from an <see cref="ICandidateIndex"/> (pgvector in a scan, memory in the eval), so both score the same
/// way. The classifier makes the final duplicate decision in a later step; this only proposes candidates.
/// </summary>
internal sealed class SimilarityMatcher(MatchingOptions options)
{
    /// <summary>How many nearest candidates an index returns for scoring: a margin over <see cref="MatchingOptions.TopK"/>.</summary>
    public int ShortlistSize => Math.Max(1, options.TopK) * 4;

    public IReadOnlyList<SignalMatch> FindMatches(float[] vector, IEnumerable<IndexedVector> candidates)
    {
        ArgumentNullException.ThrowIfNull(vector);
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates
            .Select(c => (Candidate: c, Score: Cosine(vector, c.Vector)))
            .Where(x => x.Score >= options.RelatedThreshold)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Candidate.Key, StringComparer.Ordinal)
            .Take(options.TopK)
            .Select(x => new SignalMatch(x.Candidate.SignalId, x.Candidate.Key, Math.Round(x.Score, 4), Kind(x.Score)))
            .ToList();
    }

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

    private MatchKind Kind(double score) => score >= options.DuplicateThreshold ? MatchKind.Duplicate : MatchKind.Related;
}
