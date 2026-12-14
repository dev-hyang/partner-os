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

    public static ScanRunSource Begin(Guid workspaceId, Guid runId, string source, string? cursorBefore) => new()
    {
        WorkspaceId = workspaceId,
        RunId = runId,
        Source = source,
        CursorBefore = cursorBefore,
        Status = ScanRunSourceStatus.Running,
    };
}
