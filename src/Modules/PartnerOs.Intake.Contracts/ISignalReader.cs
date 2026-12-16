namespace PartnerOs.Intake.Contracts;

/// <summary>
/// Reads stored signals for the classify step (ADR-0017 §2). Title, body and excerpts are untrusted source text
/// (ADR-0006): data to classify, never instructions. Only kept signals of the workspace are returned.
/// </summary>
public interface ISignalReader
{
    Task<IReadOnlyList<SignalForTriage>> ReadAsync(
        Guid workspaceId, IReadOnlyCollection<Guid> signalIds, CancellationToken cancellationToken);
}

/// <param name="Key">"&lt;source&gt;:&lt;sourceId&gt;".</param>
/// <param name="Candidates">The matcher's proposals stored at scan time, strongest first (ADR-0008).</param>
public sealed record SignalForTriage(
    Guid SignalId,
    string Key,
    string Source,
    string Author,
    DateTimeOffset ReceivedAt,
    string Title,
    string Body,
    IReadOnlyList<MatchedSignal> Candidates);

/// <summary>An earlier signal the matcher proposed for <see cref="SignalForTriage"/>.</summary>
/// <param name="Excerpt">The start of its body, at most <see cref="MaxExcerpt"/> characters.</param>
/// <param name="Kind">"duplicate" or "related": the matcher's suggestion, not a decision.</param>
/// <param name="Evidence">The explicit reference behind the link (ADR-0008 §3), if any.</param>
public sealed record MatchedSignal(
    Guid SignalId, string Key, string Source, string Title, string Excerpt, double Score, string Kind, string? Evidence)
{
    public const int MaxExcerpt = 1000;
}
