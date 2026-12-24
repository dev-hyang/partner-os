using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Scheduling.RunLog;

internal enum SkipReason
{
    AlreadyRunning,
    NotConfigured,

    /// <summary>Turned off in Settings → Sources.</summary>
    TurnedOff,
}

/// <summary>
/// The only way to write a run's step events (ADR-0009 §6). Messages are built here from structured fields:
/// counts, rule codes, an exception type and a redacted exception message. No method takes free text, so a raw
/// source body has no path into the log; a unit test checks that no method grows a string parameter other than
/// the source name. Events are added to the context; the caller saves them.
/// </summary>
internal sealed partial class RunEventWriter(SchedulingDbContext db, IClock clock)
{
    public void RunStarted(ScanRun run) =>
        Add(run, RunEventLevel.Info, RunStep.Poll, null,
            Invariant($"Run started by {Code(run.Trigger)} for {run.Sources.Count} source(s)."));

    public void SourceSkipped(ScanRun run, string source, SkipReason reason) =>
        Add(run, reason == SkipReason.TurnedOff ? RunEventLevel.Info : RunEventLevel.Warn, RunStep.Poll, source, $"Source skipped: {Describe(reason)}.");

    public void StepCompleted(ScanRun run, string source, ScanStepReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Breakdown.GetValueOrDefault(PollCodes.NoNewFiles) > 0)
        {
            Add(run, RunEventLevel.Info, ToStep(report.Step), source, Invariant($"{Code(report.Step)}: no new files."));
            return;
        }

        var message = new StringBuilder(Invariant($"{Code(report.Step)}: {report.Items} item(s)"));
        var parts = report.Breakdown
            .Where(kv => kv.Value > 0)
            .GroupBy(kv => Code(kv.Key), StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => Invariant($"{g.Key}={g.Sum(kv => kv.Value)}"))
            .ToList();
        if (parts.Count > 0)
        {
            message.Append(" (").AppendJoin(", ", parts).Append(')');
        }

        var needsLook = report.Breakdown.GetValueOrDefault(PollCodes.Rejected) + report.Breakdown.GetValueOrDefault(PollCodes.NotCleared) > 0;
        Add(run, needsLook ? RunEventLevel.Warn : RunEventLevel.Info, ToStep(report.Step), source, message.Append('.').ToString());
    }

    /// <summary>The classify and group steps of one source (ADR-0017 §4): counts, error types and the budget stop.</summary>
    public void TriageCompleted(ScanRun run, string source, TriageResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var classify = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["classified"] = result.Classified,
            ["needs_human"] = result.NeedsHuman,
            ["not_request"] = result.NotRequests,
            ["pending"] = result.Pending,
            ["tokens"] = (int)Math.Min(result.Tokens, int.MaxValue),
        };
        foreach (var (type, count) in result.Failures)
        {
            classify[$"error:{type}"] = count;
        }

        StepCompleted(run, source, new ScanStepReport(ScanSteps.Classify, result.Sent, classify));
        StepCompleted(run, source, new ScanStepReport(ScanSteps.Group, result.CandidatesOpened + result.SignalsLinked,
            new Dictionary<string, int>(StringComparer.Ordinal) { ["opened"] = result.CandidatesOpened, ["linked"] = result.SignalsLinked }));
        if (result.Redacted is { Count: > 0 } redacted)
        {
            // Counts per kind only (ADR-0018 §8); the values never reach the run log.
            var counts = string.Join(", ", redacted.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => Invariant($"{r.Key}={r.Value}")));
            Add(run, RunEventLevel.Info, RunStep.Classify, source, "redacted: " + counts);
        }

        if (result.BudgetReached)
        {
            Add(run, RunEventLevel.Warn, RunStep.Classify, source,
                Invariant($"Daily token budget reached: {result.Pending} signal(s) wait as pending."));
        }
        else if (result.Failures.Count > 0)
        {
            Add(run, RunEventLevel.Warn, RunStep.Classify, source,
                Invariant($"A classify call failed: {result.Pending} signal(s) wait as pending for the next run."));
        }
    }

    /// <returns>The redacted error, for <see cref="ScanRunSource.Fail"/>.</returns>
    public string TriageFailed(ScanRun run, string source, Exception error)
    {
        var described = DescribeError(error);
        Add(run, RunEventLevel.Error, RunStep.Classify, source, Invariant($"Classify failed: {described}"));
        return described;
    }

    public void SourceRetrying(ScanRun run, string source, Exception error, int attempt) =>
        Add(run, RunEventLevel.Warn, RunStep.Poll, source,
            Invariant($"Attempt {attempt} failed, retrying: {DescribeError(error)}"));

    /// <returns>The redacted error, for <see cref="ScanRunSource.Fail"/>.</returns>
    public string SourceFailed(ScanRun run, string source, Exception error, int retries)
    {
        var described = DescribeError(error);
        Add(run, RunEventLevel.Error, RunStep.Poll, source, Invariant($"Source failed after {retries} retries: {described}"));
        return described;
    }

    public void RunFinished(ScanRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var level = run.Status switch
        {
            ScanRunStatus.Succeeded or ScanRunStatus.Skipped => RunEventLevel.Info,
            ScanRunStatus.Partial or ScanRunStatus.Cancelled => RunEventLevel.Warn,
            _ => RunEventLevel.Error,
        };
        Add(run, level, RunStep.Group, null, $"Run finished: {Code(run.Status.ToString())}.");
    }

    /// <summary>"&lt;ExceptionType&gt;: &lt;redacted first line&gt;", never a stack trace or a quoted payload.</summary>
    internal static string DescribeError(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var redacted = LogRedactor.Redact(error.Message);
        return redacted.Length == 0 ? error.GetType().Name : $"{error.GetType().Name}: {redacted}";
    }

    private void Add(ScanRun run, RunEventLevel level, RunStep step, string? source, string message)
    {
        ArgumentNullException.ThrowIfNull(run);
        db.RunEvents.Add(ScanRunEvent.Create(
            run.WorkspaceId, run.Id, clock.UtcNow, level, step, source is null ? null : Code(source), message,
            PartnerOsTelemetry.CurrentTraceId));
    }

    private static RunStep ToStep(string step) => step switch
    {
        ScanSteps.Poll => RunStep.Poll,
        ScanSteps.Filter => RunStep.Filter,
        ScanSteps.Embed => RunStep.Embed,
        ScanSteps.Classify => RunStep.Classify,
        _ => RunStep.Group,
    };

    internal static string Describe(SkipReason reason) => reason switch
    {
        SkipReason.AlreadyRunning => "already running",
        SkipReason.NotConfigured => "not configured",
        SkipReason.TurnedOff => "turned off in settings",
        _ => "unknown",
    };

    /// <summary>Identifiers and rule codes only: anything else becomes "other".</summary>
    private static string Code(string value)
    {
        var lower = value.ToLowerInvariant();
        return CodePattern().IsMatch(lower) ? lower : "other";
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("^[a-z0-9][a-z0-9_:.\\-]{0,59}$")]
    private static partial Regex CodePattern();
}
