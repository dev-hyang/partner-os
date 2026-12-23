using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// Create, change and pause schedules (PRD S1 §5.4, US-7). Maintainers and up. Each change saves its audit request in
/// the same transaction (ADR-0019 §4) and becomes a settings version through the <see cref="ScheduleLedger"/>
/// (ADR-0020). A change made against an old revision gets 409.
/// </summary>
internal sealed class ScheduleCommands(
    SchedulingDbContext db, ScheduleLedger ledger, IntegrationEventRegistry events, IClock clock, ISourceScanner scanner)
{
    public async Task<CommandOutcome> CreateAsync(Caller caller, ScheduleRequest request, CancellationToken ct)
    {
        if (Validate(request) is { } problem)
        {
            return CommandOutcome.Invalid(problem);
        }

        var spec = Spec(request);
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var state = await ledger.LockAsync(caller.WorkspaceId, ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        var schedule = ScanSchedule.Create(caller.WorkspaceId, spec, caller.UserId, now);
        db.Schedules.Add(schedule);
        db.AddIntegrationEvent(events, SchedulingAudit.ScheduleChange(caller, "create", schedule.Id, [], SchedulingAudit.Snapshot(schedule), now));
        return await SaveAsync(transaction, state, caller, schedule, now, ct).ConfigureAwait(false);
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
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var state = await ledger.LockAsync(caller.WorkspaceId, ct).ConfigureAwait(false);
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
        return await SaveAsync(transaction, state, caller, schedule, now, ct).ConfigureAwait(false);
    }

    /// <summary>"Pause all" and its undo: a switch over every schedule that leaves their settings alone (ADR-0020 condition 4).</summary>
    public async Task<CommandOutcome> SetPausedAsync(Caller caller, bool paused, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var state = await ledger.LockAsync(caller.WorkspaceId, ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        if (!(paused ? state.Pause(caller.UserId, now) : state.Resume(now)))
        {
            return CommandOutcome.Refused(paused ? "All schedules are already paused." : "Schedules are not paused.");
        }

        db.AddIntegrationEvent(events, SchedulingAudit.PauseAll(caller, paused, now));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return CommandOutcome.Done(new { paused });
    }

    private async Task<CommandOutcome> SaveAsync(
        IDbContextTransaction transaction, ScheduleState state, Caller caller, ScanSchedule schedule, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await ledger.RecordAsync(state, caller, now, restoredVersion: null, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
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
