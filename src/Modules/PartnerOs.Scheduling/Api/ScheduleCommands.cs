using Microsoft.EntityFrameworkCore;
using Npgsql;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Create, change and pause schedules (PRD S1 §5.4, US-7). Maintainers and up. Each change saves its audit request in
/// the same transaction (ADR-0019 §4), and a change made against an old revision gets 409.
/// </summary>
internal sealed class ScheduleCommands(SchedulingDbContext db, IntegrationEventRegistry events, IClock clock, ISourceScanner scanner)
{
    public async Task<CommandOutcome> CreateAsync(Caller caller, ScheduleRequest request, CancellationToken ct)
    {
        if (Validate(request) is { } problem)
        {
            return CommandOutcome.Invalid(problem);
        }

        var spec = Spec(request);

        var now = clock.UtcNow;
        var schedule = ScanSchedule.Create(caller.WorkspaceId, spec, caller.UserId, now);
        db.Schedules.Add(schedule);
        db.AddIntegrationEvent(events, SchedulingAudit.ScheduleChange(caller, "create", schedule.Id, [], SchedulingAudit.Snapshot(schedule), now));
        return await SaveAsync(schedule, ct).ConfigureAwait(false);
    }

    public async Task<CommandOutcome> UpdateAsync(Caller caller, Guid id, ScheduleRequest request, CancellationToken ct)
    {
        if (request.Revision is not { } revision)
        {
            return CommandOutcome.Invalid("revision: send the revision you loaded.");
        }

        if (Validate(request) is { } problem)
        {
            return CommandOutcome.Invalid(problem);
        }

        var spec = Spec(request);

        var schedule = await db.Schedules.FirstOrDefaultAsync(s => s.WorkspaceId == caller.WorkspaceId && s.Id == id, ct).ConfigureAwait(false);
        if (schedule is null)
        {
            return CommandOutcome.NotFound;
        }

        if (schedule.Revision != revision)
        {
            return CommandOutcome.Stale;
        }

        var before = SchedulingAudit.Snapshot(schedule);
        var now = clock.UtcNow;
        schedule.Update(spec, caller.UserId, now);
        db.AddIntegrationEvent(events, SchedulingAudit.ScheduleChange(caller, "update", schedule.Id, before, SchedulingAudit.Snapshot(schedule), now));
        return await SaveAsync(schedule, ct).ConfigureAwait(false);
    }

    /// <summary>Pauses every enabled schedule of the workspace, one audit request each. Returns how many it paused.</summary>
    public async Task<CommandOutcome> PauseAllAsync(Caller caller, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var enabled = await db.Schedules.Where(s => s.WorkspaceId == caller.WorkspaceId && s.Enabled).ToListAsync(ct).ConfigureAwait(false);
        foreach (var schedule in enabled)
        {
            var before = SchedulingAudit.Snapshot(schedule);
            schedule.Pause(caller.UserId, now);
            db.AddIntegrationEvent(events, SchedulingAudit.ScheduleChange(caller, "pause", schedule.Id, before, SchedulingAudit.Snapshot(schedule), now));
        }

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return CommandOutcome.Stale;
        }

        return CommandOutcome.Done(new { paused = enabled.Count });
    }

    private async Task<CommandOutcome> SaveAsync(ScanSchedule schedule, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return CommandOutcome.Stale;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return CommandOutcome.Invalid("name: another schedule already has this name.");
        }

        return CommandOutcome.Done(new { id = schedule.Id, revision = schedule.Revision });
    }

    /// <summary>Why the request cannot be saved, naming the field (US-7); null when it can.</summary>
    private string? Validate(ScheduleRequest request) => Missing(request) ?? Spec(request).Problem(scanner.Sources.ToList());

    /// <summary>The first required field the request leaves out, named for the form.</summary>
    private static string? Missing(ScheduleRequest request) =>
        request.Name is null ? "name: required."
        : request.Cron is null ? "cron: required."
        : request.TimeZone is null ? "timeZone: required."
        : request.LookBackMinutes is null ? "lookBackMinutes: required."
        : null;

    /// <summary>Call after <see cref="Missing"/> found nothing. A new schedule is enabled unless the request says otherwise.</summary>
    private static ScheduleSpec Spec(ScheduleRequest request) =>
        new(
            request.Name!.Trim(), request.Cron!.Trim(), request.TimeZone!.Trim(), request.Sources ?? [],
            TimeSpan.FromMinutes(request.LookBackMinutes!.Value), TimeSpan.FromMinutes(request.CatchUpMinutes ?? 0),
            request.Enabled ?? true);
}
