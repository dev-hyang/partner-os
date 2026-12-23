using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Audit.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// The schedules and run log API on a real database (PRD S1 §5.4, US-7, US-8): a stale edit gets 409, every change
/// reaches the audit trail with before and after through the outbox, and the run log pages, banners and controls work.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SchedulingApiTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 14, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_schedule_is_created_and_changed_with_an_audit_trail_and_a_stale_edit_gets_409()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var caller = new Caller(workspace, "lead", null);
        var request = new ScheduleRequest("Weekday mornings", "0 8-18/2 * * 1-5", "America/Chicago", ["email"], 240, 60, null, null);

        var created = await CommandAsync(services, c => c.CreateAsync(caller, request, Ct));
        var id = Id(created);
        var stale = await CommandAsync(services, c => c.UpdateAsync(caller, id, request with { Name = "Old view", Revision = 99 }, Ct));
        var badCron = await CommandAsync(services, c => c.UpdateAsync(caller, id, request with { Cron = "0 8 * 13 *", Revision = 0 }, Ct));
        var updated = await CommandAsync(services, c => c.UpdateAsync(caller, id, request with { Enabled = false, Revision = 0 }, Ct));
        var duplicate = await CommandAsync(services, c => c.CreateAsync(caller, request, Ct));
        await DeliverAsync(services, workspace);

        Assert.Equal((CommandStatus.Done, CommandStatus.Stale, CommandStatus.Done), (created.Status, stale.Status, updated.Status));
        Assert.StartsWith("cron:", badCron.Problem, StringComparison.Ordinal);
        Assert.StartsWith("name:", duplicate.Problem, StringComparison.Ordinal);
        var view = Assert.Single((await ReadAsync<ScheduleReader, SchedulesView>(services, r => r.ListAsync(workspace, Ct))).Schedules);
        Assert.Equal((false, 1, 0), (view.Enabled, view.Revision, view.NextFires.Count));
        var audit = await AuditAsync(services, workspace);
        Assert.Equal(["schedule.create", "schedule.update"], audit.Select(a => a.Action));
        Assert.Equal(("{}", "true", "false"), (audit[0].Before, Field(audit[1].Before, "enabled"), Field(audit[1].After, "enabled")));
        Assert.Null(Field(audit[1].After, "cron"));
    }

    [Fact]
    public async Task Schedules_show_the_next_three_fires_in_utc_and_the_last_run()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var created = await CommandAsync(services, c => c.CreateAsync(
            new Caller(workspace, "lead", null), new ScheduleRequest("Mornings", "0 8 * * 1-5", "America/Chicago", [], 60, 0, null, null), Ct));
        var run = await SeedRunAsync(services, workspace, ScanRunStatus.Succeeded, Start, ScanRun.ScheduleTrigger(Id(created)));

        var view = Assert.Single((await ReadAsync<ScheduleReader, SchedulesView>(services, r => r.ListAsync(workspace, Ct))).Schedules);

        // Thursday 14:00 UTC is 08:00 Chicago (CST, UTC-6): the next fires are Friday, Monday and Tuesday at 14:00 UTC.
        Assert.Equal([Start.AddDays(1), Start.AddDays(4), Start.AddDays(5)], view.NextFires);
        Assert.Equal((run.Id, "succeeded"), (view.LastRun!.Id, view.LastRun.Status));
    }

    [Fact]
    public async Task The_run_log_pages_newest_first_and_the_banner_clears_when_acknowledged()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        for (var i = 0; i < RunReader.PageSize; i++)
        {
            await SeedRunAsync(services, workspace, ScanRunStatus.Succeeded, Start);
        }

        var failed = await SeedRunAsync(services, workspace, ScanRunStatus.Failed, Start.AddMinutes(-5));
        var caller = new Caller(workspace, "member", null);

        var first = await ReadAsync<RunReader, RunPage>(services, r => r.ListAsync(workspace, null, Ct));
        Assert.True(TimeCursor.TryDecode(first.Next, out var cursor));
        var second = await ReadAsync<RunReader, RunPage>(services, r => r.ListAsync(workspace, cursor, Ct));
        var bannerBefore = await ReadAsync<RunReader, BannerView>(services, r => r.BannerAsync(workspace, Ct));
        var acknowledged = await RunCommandAsync(services, c => c.AcknowledgeAsync(caller, failed.Id, Ct));
        var again = await RunCommandAsync(services, c => c.AcknowledgeAsync(caller, failed.Id, Ct));
        var bannerAfter = await ReadAsync<RunReader, BannerView>(services, r => r.BannerAsync(workspace, Ct));
        await DeliverAsync(services, workspace);

        Assert.Equal(RunReader.PageSize, first.Items.Count);
        Assert.Equal(failed.Id, Assert.Single(second.Items).Id);
        Assert.Null(second.Next);
        Assert.Equal(RunReader.PageSize, first.Items.Select(i => i.Id).Distinct().Count());
        Assert.Equal((1, failed.Id, 0), (bannerBefore.Count, bannerBefore.Latest!.Id, bannerAfter.Count));
        Assert.Equal((CommandStatus.Done, CommandStatus.Refused), (acknowledged.Status, again.Status));
        var audit = Assert.Single(await AuditAsync(services, workspace));
        Assert.Equal(("run.acknowledge", $"run:{failed.Id}"), (audit.Action, audit.Target));
    }

    [Fact]
    public async Task Scan_now_and_retry_queue_runs_with_their_parameters_and_a_succeeded_run_cannot_be_retried()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var caller = new Caller(workspace, "member", null);
        var partial = await SeedRunAsync(services, workspace, ScanRunStatus.Partial, Start);
        var succeeded = await SeedRunAsync(services, workspace, ScanRunStatus.Succeeded, Start);

        var scan = await RunCommandAsync(services, c => c.ScanNowAsync(caller, new ScanNowBody(["chat"], 30), Ct));
        var unknown = await RunCommandAsync(services, c => c.ScanNowAsync(caller, new ScanNowBody(["fax"], null), Ct));
        var retry = await RunCommandAsync(services, c => c.RetryAsync(caller, partial.Id, Ct));
        var refused = await RunCommandAsync(services, c => c.RetryAsync(caller, succeeded.Id, Ct));
        var cancel = await RunCommandAsync(services, c => c.CancelAsync(caller, succeeded.Id, Ct));
        await DeliverAsync(services, workspace);

        Assert.Equal((CommandStatus.Done, CommandStatus.Invalid, CommandStatus.Done), (scan.Status, unknown.Status, retry.Status));
        Assert.Equal((CommandStatus.Refused, CommandStatus.Refused), (refused.Status, cancel.Status));
        var queue = services.GetRequiredService<ScanQueue>();
        Assert.True(queue.Reader.TryRead(out var manual));
        Assert.True(queue.Reader.TryRead(out var retried));
        Assert.Equal(["chat"], manual!.Sources);
        Assert.Equal((TimeSpan.FromMinutes(30), "user", (Guid?)null), (manual.LookBack, manual.Trigger, manual.RetryOf));
        Assert.Equal(["email"], retried!.Sources);
        Assert.Equal((partial.Id, TimeSpan.FromHours(1)), (retried.RetryOf!.Value, retried.LookBack!.Value));
        Assert.Equal(["run.start", "run.retry"], (await AuditAsync(services, workspace)).Select(a => a.Action));
    }

    private ServiceProvider Services() =>
        TestServices.BuildWithSources(db.ConnectionString, s => s.AddSingleton<IClock>(new MutableClock(Start)));

    private static Guid Id(CommandOutcome outcome) =>
        (Guid)outcome.Response!.GetType().GetProperty("id")!.GetValue(outcome.Response)!;

    private static async Task<ScanRun> SeedRunAsync(
        ServiceProvider services, Guid workspace, ScanRunStatus status, DateTimeOffset at, string trigger = ScanRun.UserTrigger)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var run = ScanRun.Start(new RunParameters(workspace, trigger, ["email"], TimeSpan.FromHours(1)), at);
        run.Finish(status, at.AddMinutes(1));
        context.Runs.Add(run);
        await context.SaveChangesAsync(Ct);
        return run;
    }

    private static async Task<CommandOutcome> CommandAsync(ServiceProvider services, Func<ScheduleCommands, Task<CommandOutcome>> run)
    {
        await using var scope = services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<ScheduleCommands>());
    }

    private static async Task<CommandOutcome> RunCommandAsync(ServiceProvider services, Func<RunCommands, Task<CommandOutcome>> run)
    {
        await using var scope = services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<RunCommands>());
    }

    private static async Task<TResult> ReadAsync<TReader, TResult>(ServiceProvider services, Func<TReader, Task<TResult>> read)
        where TReader : notnull
    {
        await using var scope = services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<TReader>());
    }

    /// <summary>Delivers this workspace's scheduling outbox rows only: the database is shared, so the dispatcher never runs.</summary>
    private static async Task DeliverAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        var scheduling = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IntegrationEventPublisher>();
        var pending = await scheduling.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace && m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct);
        foreach (var message in pending)
        {
            await publisher.PublishAsync(message.Type, message.Payload, Ct);
        }
    }

    private static async Task<List<Audit.Domain.AuditEvent>> AuditAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().Events.AsNoTracking()
            .Where(e => e.WorkspaceId == workspace).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync(Ct);
    }

    private static string? Field(string? json, string name) =>
        json is not null && JsonDocument.Parse(json).RootElement.TryGetProperty(name, out var value) ? value.GetRawText() : null;
}
