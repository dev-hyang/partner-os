namespace PartnerOs.Scheduling.Contracts;

/// <summary>
/// Starts a manual scan ("Scan now", PRD S1 §5.4). Manual and scheduled runs share one pipeline and one run log;
/// only the trigger differs (ADR-0009 §4). Callers check the user's role before calling (ADR-0010).
/// </summary>
public interface IScanService
{
    /// <summary>Queues a run and returns at once; false when the queue is full.</summary>
    bool Enqueue(ScanNowRequest request);

    /// <summary>Runs a scan and waits for it to finish.</summary>
    Task<ScanRunSummary> RunAsync(ScanNowRequest request, CancellationToken cancellationToken);
}

/// <param name="Sources">Sources to scan; empty = every configured source.</param>
/// <param name="LookBack">Optional look-back override for a source's first scan.</param>
public sealed record ScanNowRequest(Guid WorkspaceId, IReadOnlyList<string> Sources, TimeSpan? LookBack = null);

/// <param name="Status">running, succeeded, partial, failed, skipped, cancelled or missed.</param>
/// <param name="Tokens">Classifier tokens of the run (PRD §5.4); <paramref name="CostUsd"/> counts priced models only.</param>
public sealed record ScanRunSummary(
    Guid RunId, string Trigger, string Status, IReadOnlyList<ScanSourceSummary> Sources, int Tokens = 0, decimal CostUsd = 0);

/// <param name="Error">Exception type and redacted message, or the skip reason.</param>
/// <param name="NeedsHuman">Signals the classify step sent to the queue as needs_human (PRD §5.4, US-8).</param>
public sealed record ScanSourceSummary(
    string Source, string Status, int Fetched, int Filtered, int New, int Duplicates, int Retries, string? Error, int NeedsHuman = 0);
