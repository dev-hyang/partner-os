namespace PartnerOs.Triage.Contracts;

/// <summary>
/// Classify, validate and group (PRD S1 §5.2 steps 4–6) for signals a scan just stored. Takes ids, returns counts:
/// no source text crosses this contract, so the run log can be written from the result (ADR-0009 §6, ADR-0017).
/// </summary>
public interface ISignalTriage
{
    /// <summary>
    /// Records every id as pending, then classifies them together with older pending signals of the workspace,
    /// oldest first, until the daily token budget is reached. Calling it again with the same ids changes nothing.
    /// </summary>
    Task<TriageResult> TriageAsync(Guid workspaceId, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken);
}

/// <param name="Sent">Signals sent to the model in this call, including older pending ones.</param>
/// <param name="Pending">Signals still waiting after this call (budget reached or a failed call).</param>
/// <param name="BudgetReached">The daily token budget stopped classification (PRD §8).</param>
/// <param name="CostUsd">0 when a model in the call has no configured price.</param>
/// <param name="NotRequests">Classified as not a request (noise): stored, but no Candidate.</param>
/// <param name="Failures">Failed calls by exception type name; never message text.</param>
/// <param name="Redacted">Values replaced before sending, by kind (person, email, secret, code, …); never values (ADR-0018 §8).</param>
public sealed record TriageResult(
    int Sent,
    int Classified,
    int NeedsHuman,
    int Pending,
    bool BudgetReached,
    long Tokens,
    decimal CostUsd,
    int CandidatesOpened,
    int SignalsLinked,
    int NotRequests,
    IReadOnlyDictionary<string, int> Failures,
    IReadOnlyDictionary<string, int>? Redacted = null)
{
    public static readonly TriageResult Empty = new(0, 0, 0, 0, false, 0, 0, 0, 0, 0, new Dictionary<string, int>());
}
