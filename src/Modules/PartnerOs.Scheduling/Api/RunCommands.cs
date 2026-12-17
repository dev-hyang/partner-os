using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Scan now, retry, cancel and acknowledge (PRD S1 §5.4, US-7, US-8). Members and up. Runs go through the same queue
/// and executor as scheduled ones (ADR-0009 §4); the run log names the trigger <c>user</c>, the audit trail names who.
/// </summary>
internal sealed class RunCommands(
    SchedulingDbContext db, IntegrationEventRegistry events, IClock clock, ISourceScanner scanner, ScanQueue queue, RunCancellation cancellations)
{
    public async Task<CommandOutcome> ScanNowAsync(Caller caller, ScanNowBody body, CancellationToken ct)
    {
        var sources = (body.Sources ?? []).Distinct(StringComparer.Ordinal).ToList();
        var configured = scanner.Sources.ToList();
        if (sources.FirstOrDefault(s => !configured.Contains(s)) is { } unknown)
        {
            return CommandOutcome.Invalid($"sources: '{(unknown.Length > 40 ? unknown[..40] : unknown)}' is not a configured source.");
        }

        if (body.LookBackMinutes is { } minutes && (minutes <= 0 || TimeSpan.FromMinutes(minutes) > ScheduleSpec.MaxLookBack))
        {
            return CommandOutcome.Invalid("lookBackMinutes: use 1 minute to 30 days.");
        }

        var lookBack = body.LookBackMinutes is { } m ? TimeSpan.FromMinutes(m) : (TimeSpan?)null;
        if (!queue.TryEnqueue(new RunParameters(caller.WorkspaceId, ScanRun.UserTrigger, sources, lookBack)))
        {
            return CommandOutcome.Busy("Too many scans are waiting. Try again in a minute.");
        }

        var after = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["sources"] = sources.Count == 0 ? configured : sources,
            ["lookBackMinutes"] = body.LookBackMinutes,
        };
        db.AddIntegrationEvent(events, SchedulingAudit.RunControl(caller, "start", "scan", [], after, clock.UtcNow));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return CommandOutcome.Done(new { queued = true });
    }

    public async Task<CommandOutcome> RetryAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var run = await FindAsync(caller, id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return CommandOutcome.NotFound;
        }

        if (!run.CanRetry)
        {
            return CommandOutcome.Refused($"Only a failed, partial or cancelled run can be retried; this one is {RunReader.Snake(run.Status)}.");
        }

        if (!queue.TryEnqueue(run.RetryParameters()))
        {
            return CommandOutcome.Busy("Too many scans are waiting. Try again in a minute.");
        }

        return await AuditAsync(caller, "retry", run, new { queued = true }, ct).ConfigureAwait(false);
    }

    public async Task<CommandOutcome> CancelAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var run = await FindAsync(caller, id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return CommandOutcome.NotFound;
        }

        if (run.Status != ScanRunStatus.Running || !cancellations.Cancel(run.Id))
        {
            return CommandOutcome.Refused("This run is not running in this app instance, so it cannot be cancelled. Reload the run.");
        }

        return await AuditAsync(caller, "cancel", run, new { cancelling = true }, ct).ConfigureAwait(false);
    }

    public async Task<CommandOutcome> AcknowledgeAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var run = await FindAsync(caller, id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return CommandOutcome.NotFound;
        }

        if (!run.Acknowledge(clock.UtcNow))
        {
            return CommandOutcome.Refused("Only an unacknowledged failed or partial run can be acknowledged.");
        }

        return await AuditAsync(caller, "acknowledge", run, new { acknowledgedAt = run.AcknowledgedAt }, ct).ConfigureAwait(false);
    }

    private Task<ScanRun?> FindAsync(Caller caller, Guid id, CancellationToken ct) =>
        db.Runs.FirstOrDefaultAsync(r => r.WorkspaceId == caller.WorkspaceId && r.Id == id, ct);

    private async Task<CommandOutcome> AuditAsync(Caller caller, string action, ScanRun run, object response, CancellationToken ct)
    {
        var before = new Dictionary<string, object?>(StringComparer.Ordinal) { ["status"] = RunReader.Snake(run.Status) };
        var after = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["status"] = RunReader.Snake(run.Status),
            ["acknowledgedAt"] = run.AcknowledgedAt,
        };
        db.AddIntegrationEvent(events, SchedulingAudit.RunControl(caller, action, $"run:{run.Id}", before, after, clock.UtcNow));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return CommandOutcome.Done(response);
    }
}
