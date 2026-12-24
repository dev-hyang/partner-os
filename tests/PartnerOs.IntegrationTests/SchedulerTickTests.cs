using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;
using PartnerOs.Scheduling.Scheduler;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// Scheduler ticks against Postgres with a fake clock (ADR-0009 §2, PRD S1 US-7 and US-8). A tick handles every schedule
/// in the database, so a test that ticks has its own; on the shared one it would record fires for other tests' schedules.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SchedulerTickTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Created = new(2026, 12, 14, 9, 0, 30, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_due_fire_queues_one_scheduled_run_and_the_next_tick_queues_nothing()
    {
        var clock = new MutableClock(Created);
        await using var services = TestServices.BuildWithSources(await db.CreateSeparateAsync(), s => s.AddSingleton<IClock>(clock));
        var schedule = await CreateScheduleAsync(services, Guid.NewGuid(), TimeSpan.FromHours(1));

        clock.UtcNow = new DateTimeOffset(2026, 12, 14, 10, 0, 20, TimeSpan.Zero);
        await TickAsync(services);
        await TickAsync(services);

        var queued = Drain(services, schedule);
        Assert.Equal((ScanRun.ScheduleTrigger(schedule), clock.UtcNow.AddSeconds(-20)), (queued[0].Trigger, queued[0].ScheduledFor));
        Assert.Single(queued);
    }

    [Fact]
    public async Task After_downtime_missed_fires_are_recorded_and_exactly_one_catch_up_is_queued()
    {
        var clock = new MutableClock(Created);
        await using var services = TestServices.BuildWithSources(await db.CreateSeparateAsync(), s => s.AddSingleton<IClock>(clock));
        var workspace = Guid.NewGuid();
        var schedule = await CreateScheduleAsync(services, workspace, catchUpWindow: TimeSpan.FromHours(1));

        // Down from 09:00:30 to 12:10: 10:00, 11:00 and 12:00 were missed; 12:00 is inside the catch-up window.
        clock.UtcNow = new DateTimeOffset(2026, 12, 14, 12, 10, 0, TimeSpan.Zero);
        await TickAsync(services);

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var missed = await context.Runs.Where(r => r.WorkspaceId == workspace && r.Status == ScanRunStatus.Missed)
            .OrderBy(r => r.ScheduledFor).Select(r => r.ScheduledFor!.Value.Hour).ToListAsync(Ct);
        Assert.Equal([10, 11, 12], missed);

        var queued = Assert.Single(Drain(services, schedule));
        Assert.Equal(("catch-up for a missed fire", 12), (queued.Reason, queued.ScheduledFor!.Value.Hour));
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero),
            (await context.Schedules.SingleAsync(s => s.Id == schedule, Ct)).LastFiredAt);
    }

    private static async Task<Guid> CreateScheduleAsync(ServiceProvider services, Guid workspace, TimeSpan catchUpWindow)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var schedule = ScanSchedule.Create(
            workspace, "hourly", "0 * * * *", "America/Chicago", ["email"], TimeSpan.FromDays(1), catchUpWindow, "user:lead", Created);
        context.Schedules.Add(schedule);
        await context.SaveChangesAsync(Ct);
        return schedule.Id;
    }

    private static async Task<int> TickAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ScheduleTicker>().TickAsync(Ct);
    }

    private static List<RunParameters> Drain(ServiceProvider services, Guid scheduleId)
    {
        var queue = services.GetRequiredService<ScanQueue>();
        var items = new List<RunParameters>();
        while (queue.Reader.TryRead(out var item))
        {
            if (item.Trigger == ScanRun.ScheduleTrigger(scheduleId))
            {
                items.Add(item);
            }
        }

        return items;
    }
}
