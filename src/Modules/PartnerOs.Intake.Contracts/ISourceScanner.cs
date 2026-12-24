namespace PartnerOs.Intake.Contracts;

/// <summary>
/// Runs the Intake part of the pipeline (poll → filter → embed and match) for one source and returns counts only.
/// The Scheduling module calls this for each source of a run (ADR-0009 §4, ADR-0014 §2).
/// </summary>
public interface ISourceScanner
{
    /// <summary>Names of the sources this instance can scan.</summary>
    IReadOnlyList<string> Sources { get; }

    Task<SourceScanResult> ScanAsync(SourceScanRequest request, CancellationToken cancellationToken);
}

/// <param name="LookBack">Items older than now minus this are skipped on a source's first scan; null = no limit.</param>
public sealed record SourceScanRequest(Guid WorkspaceId, string Source, TimeSpan? LookBack);

/// <summary>
/// What one source scan did. It carries counts and rule codes, never source text, so the run log can be written
/// from it without seeing any message body (ADR-0009 §6).
/// </summary>
public sealed record SourceScanResult(
    string Source,
    string? CursorBefore,
    string? CursorAfter,
    int Fetched,
    int Filtered,
    int New,
    int Unchanged,
    int Duplicates,
    IReadOnlyList<ScanStepReport> Steps,
    IReadOnlyList<Guid>? KeptSignalIds = null)
{
    /// <summary>New signals that passed the filter, in arrival order: what the classify step gets (ADR-0017).</summary>
    public IReadOnlyList<Guid> Kept => KeptSignalIds ?? [];
}

/// <summary>One pipeline step of a source scan.</summary>
/// <param name="Step">One of <see cref="ScanSteps"/>.</param>
/// <param name="Items">Items the step handled.</param>
/// <param name="Breakdown">Counts per rule code, for example {"bot_author": 3}. Keys are codes, not text.</param>
public sealed record ScanStepReport(string Step, int Items, IReadOnlyDictionary<string, int> Breakdown);

/// <summary>Codes in the poll step's breakdown that the run log words specially (ADR-0022 §5).</summary>
public static class PollCodes
{
    public const string NoNewFiles = "no_new_files";
    public const string Rejected = "rejected";
    public const string Busy = "busy";
    public const string NotCleared = "not_cleared";
}

/// <summary>Pipeline step names shared by Intake and the run log (PRD S1 §5.4).</summary>
public static class ScanSteps
{
    public const string Poll = "poll";
    public const string Filter = "filter";

    /// <summary>Embed and match (PRD S1 §5.2 step 3): the breakdown carries duplicate and related counts.</summary>
    public const string Embed = "embed";

    /// <summary>Classify and validate (steps 4–5): classified, needs_human, pending, tokens.</summary>
    public const string Classify = "classify";

    /// <summary>Group (step 6): candidates opened and signals linked.</summary>
    public const string Group = "group";
}
