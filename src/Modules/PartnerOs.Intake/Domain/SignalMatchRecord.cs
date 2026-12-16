namespace PartnerOs.Intake.Domain;

/// <summary>
/// One candidate the matcher proposed for a signal at scan time (ADR-0017 §1), stored so the classify step sees the
/// same candidates the scan saw. A proposal, not a decision: Triage decides duplicate or related.
/// </summary>
internal sealed class SignalMatchRecord
{
    public const int MaxEvidenceLength = 300;

    private SignalMatchRecord()
    {
    }

    public Guid WorkspaceId { get; private set; }

    public Guid SignalId { get; private set; }

    public Guid MatchedSignalId { get; private set; }

    public double Score { get; private set; }

    /// <summary>"duplicate" or "related".</summary>
    public string Kind { get; private set; } = string.Empty;

    public string? Evidence { get; private set; }

    /// <summary>Order in the matcher's list, 0 = strongest.</summary>
    public int Rank { get; private set; }

    public static SignalMatchRecord Create(
        Guid workspaceId, Guid signalId, Guid matchedSignalId, double score, string kind, string? evidence, int rank) => new()
    {
        WorkspaceId = workspaceId,
        SignalId = signalId,
        MatchedSignalId = matchedSignalId,
        Score = score,
        Kind = kind,
        Evidence = evidence is { Length: > MaxEvidenceLength } ? evidence[..MaxEvidenceLength] : evidence,
        Rank = rank,
    };
}
