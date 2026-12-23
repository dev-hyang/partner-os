using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.RunLog;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Scheduling.Runs;

/// <summary>
/// Executes one run: lock each source, scan it with retries, and write the run, per-source rows and step events
/// as it goes so the UI can show live progress (ADR-0009 §3–§7). A source another run holds is skipped and
/// recorded; one failing source makes the run partial, not failed.
/// </summary>
internal sealed class ScanRunExecutor(
    SchedulingDbContext db,
    IServiceScopeFactory scopes,
    ISourceLockProvider locks,
    RunEventWriter events,
    IClock clock,
    IOptions<SchedulingOptions> options,
    RunCancellation cancellations)
{
    public async Task<ScanRun> ExecuteAsync(RunParameters parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using var activity = PartnerOsTelemetry.Source.StartActivity("scan.run");
        activity?.SetTag("partneros.trigger", parameters.Trigger);

        var configured = ConfiguredSources();
        var requested = parameters.Sources.Count == 0 ? configured : parameters.Sources.Distinct(StringComparer.Ordinal).ToList();
        parameters = parameters with
        {
            Sources = requested,
            ScheduleRevision = parameters.ScheduleRevision ?? await CurrentRevisionAsync(parameters.WorkspaceId, cancellationToken).ConfigureAwait(false),
        };

        var held = new Dictionary<string, IAsyncDisposable>(StringComparer.Ordinal);
        try
        {
            foreach (var source in requested.Where(configured.Contains))
            {
                var handle = await locks.TryAcquireAsync(parameters.WorkspaceId, source, cancellationToken).ConfigureAwait(false);
                if (handle is not null)
                {
                    held[source] = handle;
                }
            }

            return held.Count == 0
                ? await RecordSkippedAsync(parameters, configured, cancellationToken).ConfigureAwait(false)
                : await RunAsync(parameters, configured, held.Keys.ToList(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            foreach (var handle in held.Values)
            {
                await handle.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private Task<int> CurrentRevisionAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        db.ScheduleStates.Where(s => s.WorkspaceId == workspaceId).Select(s => s.Revision).FirstOrDefaultAsync(cancellationToken);

    private async Task<ScanRun> RecordSkippedAsync(RunParameters parameters, List<string> configured, CancellationToken cancellationToken)
    {
        var anyConfigured = parameters.Sources.Any(configured.Contains);
        var run = ScanRun.Skip(parameters, anyConfigured ? "already running" : "no configured source", clock.UtcNow);
        db.Runs.Add(run);
        AddSkippedSources(run, parameters.Sources, configured, held: []);
        events.RunFinished(run);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return run;
    }

    private async Task<ScanRun> RunAsync(
        RunParameters parameters, List<string> configured, List<string> held, CancellationToken cancellationToken)
    {
        var run = ScanRun.Start(parameters, clock.UtcNow);
        db.Runs.Add(run);
        events.RunStarted(run);
        AddSkippedSources(run, parameters.Sources, configured, held);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var outcomes = new List<ScanRunSourceStatus>();
        using var registration = cancellations.Register(run.Id, cancellationToken);
        try
        {
            foreach (var source in held)
            {
                outcomes.Add(await ScanSourceAsync(run, source, registration.Token).ConfigureAwait(false));
            }

            run.Finish(RunStatusRules.Final(outcomes), clock.UtcNow);
        }
        catch (OperationCanceledException) when (registration.Token.IsCancellationRequested)
        {
            run.Finish(ScanRunStatus.Cancelled, clock.UtcNow);
        }

        events.RunFinished(run);
        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return run;
    }

    private async Task<ScanRunSourceStatus> ScanSourceAsync(ScanRun run, string source, CancellationToken cancellationToken)
    {
        using var activity = PartnerOsTelemetry.Source.StartActivity("scan.source");
        activity?.SetTag("partneros.source", source);
        var row = ScanRunSource.Begin(run.WorkspaceId, run.Id, source, cursorBefore: null);
        db.RunSources.Add(row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var retry = new SourceRetry(options.Value, (error, attempt) => events.SourceRetrying(run, source, error, attempt));
        var request = new SourceScanRequest(run.WorkspaceId, source, run.LookBack);
        try
        {
            var result = await retry.ExecuteAsync(ct => ScanOnceAsync(request, ct), cancellationToken).ConfigureAwait(false);
            foreach (var step in result.Steps)
            {
                events.StepCompleted(run, source, step);
            }

            var (triage, error) = await TriageAsync(run, source, result.Kept, cancellationToken).ConfigureAwait(false);
            if (triage is null)
            {
                row.Fail(error ?? "classify failed", retry.Retries);
            }
            else
            {
                row.Succeed(new SourceCounts(result.Fetched, result.Filtered, result.New, result.Duplicates, triage.NeedsHuman),
                    result.CursorBefore, result.CursorAfter, retry.Retries);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            row.Fail("cancelled", retry.Retries);
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            row.Fail(events.SourceFailed(run, source, ex, retry.Retries), retry.Retries);
        }

        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return row.Status;
    }

    /// <summary>
    /// Classify and group the source's new signals (ADR-0017 §4). Not retried: the scan already stored them, and Triage
    /// keeps them pending on its side. A null result (with the redacted error) means Triage itself failed, which fails the source.
    /// </summary>
    private async Task<(TriageResult? Result, string? Error)> TriageAsync(ScanRun run, string source, IReadOnlyList<Guid> kept, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetService<ISignalTriage>();
        if (triage is null)
        {
            return (TriageResult.Empty, null);
        }

        try
        {
            var result = await triage.TriageAsync(run.WorkspaceId, kept, cancellationToken).ConfigureAwait(false);
            run.AddUsage(result.Tokens, result.CostUsd);
            events.TriageCompleted(run, source, result);
            return (result, null);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, events.TriageFailed(run, source, ex));
        }
    }

    /// <summary>Each attempt gets its own scope, so a failed attempt's tracked entities never leak into a retry.</summary>
    private async ValueTask<SourceScanResult> ScanOnceAsync(SourceScanRequest request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var scanner = scope.ServiceProvider.GetRequiredService<ISourceScanner>();
        return await scanner.ScanAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private List<string> ConfiguredSources()
    {
        using var scope = scopes.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ISourceScanner>().Sources.ToList();
    }

    private void AddSkippedSources(ScanRun run, IReadOnlyList<string> requested, List<string> configured, List<string> held)
    {
        foreach (var source in requested.Where(s => !held.Contains(s)))
        {
            var reason = configured.Contains(source) ? SkipReason.AlreadyRunning : SkipReason.NotConfigured;
            var text = reason == SkipReason.AlreadyRunning ? "already running" : "not configured";
            db.RunSources.Add(ScanRunSource.Skipped(run.WorkspaceId, run.Id, source, text));
            events.SourceSkipped(run, source, reason);
        }
    }
}

internal static class RunStatusRules
{
    /// <summary>All scanned sources succeeded → succeeded; none → failed; otherwise partial (ADR-0009 §7).</summary>
    public static ScanRunStatus Final(IReadOnlyCollection<ScanRunSourceStatus> outcomes)
    {
        var succeeded = outcomes.Count(o => o == ScanRunSourceStatus.Succeeded);
        var failed = outcomes.Count(o => o == ScanRunSourceStatus.Failed);
        if (failed == 0)
        {
            return ScanRunStatus.Succeeded;
        }

        return succeeded == 0 ? ScanRunStatus.Failed : ScanRunStatus.Partial;
    }
}
