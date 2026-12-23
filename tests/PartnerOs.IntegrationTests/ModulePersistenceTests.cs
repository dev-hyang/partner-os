using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Domain;
using PartnerOs.Audit.Persistence;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>Round trips for the Triage, Scheduling, Access and Audit models, including DB-level rules.</summary>
[Trait("Category", "Integration")]
public sealed class ModulePersistenceTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Candidate_keeps_its_signal_ids_and_state_text()
    {
        var candidate = Candidate.Open(Guid.NewGuid(), [Guid.NewGuid(), Guid.NewGuid()], Now);
        await SaveAsync<TriageDbContext>(c => c.Candidates.Add(candidate));

        var state = await Db.ScalarAsync(db.ConnectionString, "SELECT state FROM triage.candidates WHERE id = @id", ("id", candidate.Id));
        var stored = await QueryAsync<TriageDbContext, Candidate>(c => c.Candidates.SingleAsync(x => x.Id == candidate.Id));
        Assert.Equal("open", state);
        Assert.Equal(candidate.SignalIds, stored.SignalIds);
    }

    [Fact]
    public async Task Run_log_round_trips_with_per_source_counts_and_events()
    {
        var workspace = Guid.NewGuid();
        var schedule = ScanSchedule.Create(workspace, "weekday mornings", "0 8 * * 1-5", "America/Chicago", ["email"],
            TimeSpan.FromHours(24), TimeSpan.FromHours(2), "user:owner", Now);
        var run = ScanRun.Skip(workspace, ScanRun.ScheduleTrigger(schedule.Id), ["email"], "already running", Now);
        await SaveAsync<SchedulingDbContext>(c =>
        {
            c.Schedules.Add(schedule);
            c.Runs.Add(run);
            c.RunSources.Add(ScanRunSource.Begin(workspace, run.Id, "email", cursorBefore: null));
            c.RunEvents.Add(ScanRunEvent.Create(workspace, run.Id, Now, RunEventLevel.Warn, RunStep.Poll, "email", "skipped", null));
        });

        var status = await Db.ScalarAsync(db.ConnectionString, "SELECT status FROM scheduling.scan_runs WHERE id = @id", ("id", run.Id));
        var events = await Db.ScalarAsync(db.ConnectionString, "SELECT count(*) FROM scheduling.scan_run_events WHERE run_id = @id", ("id", run.Id));
        var stored = await QueryAsync<SchedulingDbContext, ScanSchedule>(c => c.Schedules.SingleAsync(x => x.Id == schedule.Id));
        Assert.Equal("skipped", status);
        Assert.Equal(1L, events);
        Assert.Equal(TimeSpan.FromHours(24), stored.LookBack);
    }

    [Fact]
    public async Task A_workspace_cannot_have_two_owners()
    {
        var workspace = Guid.NewGuid();
        await SaveAsync<AccessDbContext>(c =>
        {
            c.Members.Add(Member.Join(workspace, "owner-1", Role.Owner, null, Now));
            c.Members.Add(Member.Join(workspace, "maint-1", Role.Maintainer, "owner-1", Now));
        });

        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        context.Members.Add(Member.Join(workspace, "owner-2", Role.Owner, null, Now));
        await Db.AssertRejectedAsync(context, PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task Settings_versions_are_unique_per_tab()
    {
        var first = SettingsVersion.After(null, Guid.NewGuid(), "general", """{"name":"Demo"}""", "[]", "user:owner", Now);
        await SaveAsync<AccessDbContext>(c => c.SettingsVersions.Add(first));

        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        context.SettingsVersions.Add(SettingsVersion.After(null, first.WorkspaceId, "general", "{}", "[]", "user:owner", Now));
        await Db.AssertRejectedAsync(context, PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task Audit_events_store_decision_text_and_reject_levels_above_L3()
    {
        var evt = AuditEvent.Record(Guid.NewGuid(), "agent:triage@1.0.0", "tracker.create", "tracker:INT-1", 2,
            AuditDecision.NeedsApproval, Now, details: """{"reason":"L2 in S1"}""");
        await SaveAsync<AuditDbContext>(c => c.Events.Add(evt));

        var decision = await Db.ScalarAsync(db.ConnectionString, "SELECT decision FROM audit.audit_events WHERE id = @id", ("id", evt.Id));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Db.ScalarAsync(db.ConnectionString,
            "UPDATE audit.audit_events SET level = 4 WHERE id = @id", ("id", evt.Id)));
        Assert.Equal("needs_approval", decision);
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    private async Task SaveAsync<TContext>(Action<TContext> change)
        where TContext : DbContext
    {
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        change(context);
        await context.SaveChangesAsync();
    }

    private async Task<TResult> QueryAsync<TContext, TResult>(Func<TContext, Task<TResult>> query)
        where TContext : DbContext
    {
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TContext>());
    }
}
