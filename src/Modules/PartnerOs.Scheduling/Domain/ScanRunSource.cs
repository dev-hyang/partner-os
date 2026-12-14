namespace PartnerOs.Scheduling.Domain;

internal enum ScanRunSourceStatus
{
    Running,
    Succeeded,
    Failed,
    Skipped,
}

/// <summary>Per-source counts and cursors inside a run (PRD S1 §5.4, US-8).</summary>
internal sealed class ScanRunSource
{
    private ScanRunSource()
    {
    }

    public Guid RunId { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public Guid WorkspaceId { get; private set; }

    public string? CursorBefore { get; private set; }

    public string? CursorAfter { get; private set; }

    public int Fetched { get; private set; }

    public int Filtered { get; private set; }

    public int New { get; private set; }

    public int Duplicates { get; private set; }

    public int NeedsHuman { get; private set; }

    public ScanRunSourceStatus Status { get; private set; }

    /// <summary>Error type and redacted message only (ADR-0009 §6).</summary>
    public string? Error { get; private set; }

    public int Retries { get; private set; }

    public const int MaxErrorLength = 500;

    public static ScanRunSource Begin(Guid workspaceId, Guid runId, string source, string? cursorBefore) => new()
    {
        WorkspaceId = workspaceId,
        RunId = runId,
        Source = source,
        CursorBefore = cursorBefore,
        Status = ScanRunSourceStatus.Running,
    };

    public static ScanRunSource Skipped(Guid workspaceId, Guid runId, string source, string reason) => new()
    {
        WorkspaceId = workspaceId,
        RunId = runId,
        Source = source,
        Status = ScanRunSourceStatus.Skipped,
        Error = reason,
    };

    public void Succeed(SourceCounts counts, string? cursorBefore, string? cursorAfter, int retries)
    {
        ArgumentNullException.ThrowIfNull(counts);
        EnsureRunning();
        Fetched = counts.Fetched;
        Filtered = counts.Filtered;
        New = counts.New;
        Duplicates = counts.Duplicates;
        NeedsHuman = counts.NeedsHuman;
        CursorBefore = cursorBefore;
        CursorAfter = cursorAfter;
        Retries = retries;
        Status = ScanRunSourceStatus.Succeeded;
    }

    /// <param name="redactedError">"&lt;ExceptionType&gt;: &lt;redacted message&gt;" from the RunEventWriter's redactor.</param>
    public void Fail(string redactedError, int retries)
    {
        EnsureRunning();
        Error = redactedError.Length > MaxErrorLength ? redactedError[..MaxErrorLength] : redactedError;
        Retries = retries;
        CursorAfter = CursorBefore;
        Status = ScanRunSourceStatus.Failed;
    }

    private void EnsureRunning()
    {
        if (Status != ScanRunSourceStatus.Running)
        {
            throw new InvalidOperationException($"Source {Source} of run {RunId} is {Status}, not running.");
        }
    }
}

/// <summary>Per-source counts of a finished source scan (PRD S1 US-8).</summary>
internal sealed record SourceCounts(int Fetched, int Filtered, int New, int Duplicates, int NeedsHuman);
