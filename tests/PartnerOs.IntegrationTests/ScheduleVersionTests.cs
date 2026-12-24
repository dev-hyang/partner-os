using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Access.Settings;
using PartnerOs.Audit.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.Scheduling.Scheduler;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>ADR-0020's four conditions on a real database: ordered versions, safe restore, runs that name their revision, and a pause outside the history.</summary>
[Trait("Category", "Integration")]
public sealed class ScheduleVersionTests(PostgresFixture db) : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 23, 9, 0, 30, TimeSpan.Zero);

    private readonly Guid workspace = Guid.NewGuid();
    private readonly MutableClock clock = new(Start);
    private ServiceProvider? built;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ServiceProvider Services => built ??= Build(db.ConnectionString);

    private ServiceProvider Build(string connection) => TestServices.BuildWithSources(connection, s => s.AddSingleton<IClock>(clock));

    private Caller Lead => new(workspace, "lead", null);

    private SettingsCaller Owner => new(workspace, "owner", null);

    public async ValueTask DisposeAsync()
    {
        if (built is not null)
        {
            await built.DisposeAsync();
        }
    }

    [Fact]
    public async Task Each_change_is_the_next_version_with_its_diff_and_a_late_or_repeated_event_changes_nothing()
    {
        var id = await CreateAsync("Mornings");
        await UpdateAsync(id, Request("Mornings") with { Cron = "0 9 * * *", Revision = 0 });
        var events = await PendingAsync();

        await PublishAsync(events[1]);
        await PublishAsync(events[0]);
        await PublishAsync(events[1]);
        var outOfOrder = await VersionsAsync();
        await UpdateAsync(id, Request("Evenings") with { Cron = "0 9 * * *", Revision = 1 });
        await DeliverAsync();

        Assert.Equal([1, 2], events.Select(e => e.Revision));
        Assert.Equal((1, (int?)2), (Assert.Single(outOfOrder).Version, outOfOrder[0].SourceRevision));
        var versions = await VersionsAsync();
        Assert.Equal([2, 3], versions.Select(v => v.SourceRevision!.Value));
        Assert.Equal(("user:lead", 2), (versions[1].ChangedBy, versions[1].Version));
        Assert.Contains("schedules[Evenings].name", versions[1].Diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Schedules_from_before_versioning_become_revision_zero_with_the_first_change()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            context.Schedules.Add(ScanSchedule.Create(
                workspace, "Old", "0 8 * * *", "UTC", ["email"], TimeSpan.FromHours(1), TimeSpan.Zero, "maria", Start.AddDays(-3)));
            await context.SaveChangesAsync(Ct);
        }

        await CreateAsync("New");
        await DeliverAsync();

        var versions = await VersionsAsync();
        Assert.Equal([0, 1], versions.Select(v => v.SourceRevision!.Value));
        Assert.Equal(("user:maria", Start.AddDays(-3)), (versions[0].ChangedBy, versions[0].ChangedAt));
        Assert.DoesNotContain("New", versions[0].Snapshot, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changes_made_at_the_same_time_get_consecutive_revisions()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => CreateAsync($"Schedule {i}")));
        var events = await PendingAsync();

        Assert.Equal(Enumerable.Range(1, 8), events.Select(e => e.Revision));
        Assert.Equal(Enumerable.Range(1, 8), events.Select(e => ScheduleSnapshot.Parse(e.Snapshot)!.Schedules.Count));
    }

    [Fact]
    public async Task A_restore_replaces_the_whole_set_and_keeps_fire_positions_run_history_and_the_pause()
    {
        var (a, b) = (await CreateAsync("A"), await CreateAsync("B"));
        await UpdateAsync(a, Request("Temp") with { Revision = 0 });
        await UpdateAsync(b, Request("A") with { Revision = 0 });
        await UpdateAsync(a, Request("B") with { Revision = 1 });
        var c = await CreateAsync("C");
        await DeliverAsync();
        await FireAsync(c);
        await PauseAsync(true);

        // Version 2 has A and B under their first names and no C: two names swap back and one schedule goes.
        var restored = await RestoreAsync(version: 2, baseVersion: 6);
        await DeliverAsync();

        Assert.Equal(SettingsStatus.Saved, restored.Status);
        var view = await ReadSchedulesAsync();
        Assert.Equal([("A", a), ("B", b)], view.Schedules.Select(s => (s.Name, s.Id)));
        Assert.NotNull(view.Paused);
        var latest = (await VersionsAsync())[^1];
        Assert.Equal((7, (int?)2, "user:owner"), (latest.Version, latest.RestoredFrom, latest.ChangedBy));
        var audit = Assert.Single(await AuditsAsync("settings.restore"));
        Assert.Contains("\"C\"", audit.Before, StringComparison.Ordinal);
        Assert.Equal("C", (await RunNameAsync(c)));

        // Undoing the restore brings C back as the same schedule, with its fire position.
        Assert.Equal(SettingsStatus.Saved, (await RestoreAsync(version: 6, baseVersion: 7)).Status);
        await using var scope = Services.CreateAsyncScope();
        var again = await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Schedules.SingleAsync(s => s.Id == c, Ct);
        Assert.Equal(("C", (DateTimeOffset?)Start), (again.Name, again.LastFiredAt));
    }

    [Fact]
    public async Task A_restore_based_on_an_old_revision_is_a_conflict_and_applies_nothing()
    {
        var id = await CreateAsync("A");
        await UpdateAsync(id, Request("B") with { Revision = 0 });
        await DeliverAsync();
        await UpdateAsync(id, Request("C") with { Revision = 1 });

        // The history still ends at version 2: the third change has not been delivered yet.
        var stale = await RestoreAsync(version: 1, baseVersion: 2);

        Assert.Equal(SettingsStatus.Stale, stale.Status);
        Assert.Equal("C", Assert.Single((await ReadSchedulesAsync()).Schedules).Name);
        Assert.Equal(SettingsStatus.NotFound, (await RestoreAsync(version: 9, baseVersion: 2)).Status);
    }

    [Fact]
    public async Task A_restore_with_one_schedule_that_is_no_longer_valid_applies_nothing()
    {
        await CreateAsync("Kept");
        await DeliverAsync();
        var snapshot = new ScheduleSnapshot(
        [
            new ScheduleSnapshotItem(Guid.NewGuid(), "Fine", "0 8 * * *", "UTC", [], 60, 0, true),
            new ScheduleSnapshotItem(Guid.NewGuid(), "Gone source", "0 8 * * *", "UTC", ["fax"], 60, 0, true),
        ]);
        await using (var scope = Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
            var latest = await context.LatestSettingsAsync(workspace, SettingsTabs.Schedules, Ct);
            context.SettingsVersions.Add(SettingsVersion.After(
                latest, workspace, SettingsTabs.Schedules, snapshot.ToJson(), "[]", "user:lead", Start, sourceRevision: 1));
            await context.SaveChangesAsync(Ct);
        }

        var invalid = await RestoreAsync(version: 2, baseVersion: 1);

        Assert.Equal(SettingsStatus.Invalid, invalid.Status);
        Assert.StartsWith("'Gone source': sources:", invalid.Problem, StringComparison.Ordinal);
        Assert.Equal("Kept", Assert.Single((await ReadSchedulesAsync()).Schedules).Name);
        Assert.Empty(await AuditsAsync("settings.restore"));
    }

    [Fact]
    public async Task Pause_all_stops_fires_without_a_version_and_paused_time_is_neither_missed_nor_caught_up()
    {
        built = Build(await db.CreateSeparateAsync()); // A tick handles every schedule in the database, so not the shared one.
        var id = await CreateAsync("Hourly", "0 * * * *");
        await PauseAsync(true);
        Assert.Equal(CommandStatus.Refused, (await PauseAsync(true)).Status);
        clock.UtcNow = Start.AddHours(3);
        await TickAsync();
        Assert.Empty((await ReadSchedulesAsync()).Schedules[0].NextFires);
        await PauseAsync(false);
        await TickAsync();
        Assert.Empty(Drain(id));

        clock.UtcNow = Start.AddHours(4);
        await TickAsync();
        await DeliverAsync();

        Assert.Equal(1, Assert.Single(Drain(id)).ScheduleRevision);
        await using var scope = Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Runs.AnyAsync(r => r.WorkspaceId == workspace, Ct));
        Assert.Single(await VersionsAsync());
        Assert.Single(await AuditsAsync("schedule.pause_all"));
        Assert.Single(await AuditsAsync("schedule.resume_all"));
    }

    [Fact]
    public async Task A_manual_run_records_the_revision_in_force_when_it_starts()
    {
        await CreateAsync("A");
        await CreateAsync("B");
        await using var scope = Services.CreateAsyncScope();

        var run = await scope.ServiceProvider.GetRequiredService<ScanRunExecutor>()
            .ExecuteAsync(new RunParameters(workspace, ScanRun.UserTrigger, ["unknown"]), Ct);
        var detail = await scope.ServiceProvider.GetRequiredService<RunReader>().FindAsync(workspace, run.Id, Ct);

        Assert.Equal(2, detail!.ScheduleRevision);
    }

    private static ScheduleRequest Request(string name, string cron = "0 8 * * *") => new(name, cron, "UTC", ["email"], 60, 60, null, null);

    private async Task<Guid> CreateAsync(string name, string cron = "0 8 * * *")
    {
        var outcome = await WithAsync<ScheduleCommands, CommandOutcome>(c => c.CreateAsync(Lead, Request(name, cron), Ct));
        return (Guid)outcome.Response!.GetType().GetProperty("id")!.GetValue(outcome.Response)!;
    }

    private async Task UpdateAsync(Guid id, ScheduleRequest request) =>
        Assert.Equal(CommandStatus.Done, (await WithAsync<ScheduleCommands, CommandOutcome>(c => c.UpdateAsync(Lead, id, request, Ct))).Status);

    private Task<CommandOutcome> PauseAsync(bool paused) => WithAsync<ScheduleCommands, CommandOutcome>(c => c.SetPausedAsync(Lead, paused, Ct));

    private Task<SettingsOutcome> RestoreAsync(int version, int baseVersion) =>
        WithAsync<SettingsCommands, SettingsOutcome>(c => c.RestoreAsync(Owner, SettingsTabs.Schedules, version, baseVersion, Ct));

    private Task<SchedulesView> ReadSchedulesAsync() => WithAsync<ScheduleReader, SchedulesView>(r => r.ListAsync(workspace, Ct));

    private Task<int> TickAsync() => WithAsync<ScheduleTicker, int>(t => t.TickAsync(Ct));

    private Task<List<SettingsVersion>> VersionsAsync() => WithAsync<AccessDbContext, List<SettingsVersion>>(c =>
        c.SettingsVersions.AsNoTracking().Where(v => v.WorkspaceId == workspace && v.Tab == SettingsTabs.Schedules).OrderBy(v => v.Version).ToListAsync(Ct));

    private Task<List<Audit.Domain.AuditEvent>> AuditsAsync(string action) => WithAsync<AuditDbContext, List<Audit.Domain.AuditEvent>>(c =>
        c.Events.AsNoTracking().Where(e => e.WorkspaceId == workspace && e.Action == action).ToListAsync(Ct));

    private async Task<TResult> WithAsync<TService, TResult>(Func<TService, Task<TResult>> run)
        where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>Records a fire and a finished run of the schedule at <see cref="Start"/>.</summary>
    private async Task FireAsync(Guid id)
    {
        await using var scope = Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await context.Schedules.SingleAsync(s => s.Id == id, Ct)).RecordFired(Start);
        var run = ScanRun.Start(new RunParameters(workspace, ScanRun.ScheduleTrigger(id), ["email"]), Start);
        run.Finish(ScanRunStatus.Succeeded, Start.AddMinutes(1));
        context.Runs.Add(run);
        await context.SaveChangesAsync(Ct);
    }

    private async Task<string?> RunNameAsync(Guid scheduleId) =>
        (await WithAsync<RunReader, RunPage>(r => r.ListAsync(workspace, null, Ct))).Items.Single(i => i.Trigger == ScanRun.ScheduleTrigger(scheduleId)).ScheduleName;

    private List<RunParameters> Drain(Guid scheduleId)
    {
        var items = new List<RunParameters>();
        while (Services.GetRequiredService<ScanQueue>().Reader.TryRead(out var item))
        {
            items.Add(item);
        }

        return items.Where(i => i.Trigger == ScanRun.ScheduleTrigger(scheduleId)).ToList();
    }

    private async Task<List<SettingsChanged>> PendingAsync()
    {
        var payloads = await WithAsync<SchedulingDbContext, List<string>>(c => c.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace && m.Type == SettingsChanged.EventName).Select(m => m.Payload).ToListAsync(Ct));
        return payloads.Select(p => System.Text.Json.JsonSerializer.Deserialize<SettingsChanged>(p)!).OrderBy(e => e.Revision).ToList();
    }

    private Task<bool> PublishAsync(SettingsChanged e) => WithAsync<IIntegrationEventConsumer<SettingsChanged>, bool>(async c =>
    {
        await c.HandleAsync(e, Ct);
        return true;
    });

    /// <summary>Delivers this workspace's scheduling events, repeats included: consumers must not mind.</summary>
    private async Task DeliverAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IntegrationEventPublisher>();
        var pending = await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace).OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).ToListAsync(Ct);
        foreach (var message in pending)
        {
            await publisher.PublishAsync(message.Type, message.Payload, Ct);
        }
    }
}
