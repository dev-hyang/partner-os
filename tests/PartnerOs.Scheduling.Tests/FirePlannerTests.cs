using PartnerOs.Scheduling.Cron;

namespace PartnerOs.Scheduling.Tests;

/// <summary>On-time, missed and catch-up fires (ADR-0009 §2, PRD S1 US-7 and US-8).</summary>
public sealed class FirePlannerTests
{
    private static readonly CronSchedule Hourly = CronSchedule.Parse("0 * * * *", "UTC");
    private static readonly DateTimeOffset Noon = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    [Fact]
    public void Nothing_is_due_between_fire_times()
    {
        var plan = FirePlanner.Plan(Hourly, Noon, TwoHours, Noon.AddMinutes(30));

        Assert.Same(FirePlan.Nothing, plan);
    }

    [Fact]
    public void A_fire_seen_within_the_grace_runs_on_time()
    {
        var plan = FirePlanner.Plan(Hourly, Noon.AddMinutes(-30), TwoHours, Noon.AddSeconds(20));

        Assert.Equal((Noon, false), (plan.Run, plan.IsCatchUp));
        Assert.Empty(plan.Missed);
        Assert.Equal(Noon, plan.Handled);
    }

    [Fact]
    public void After_downtime_every_missed_fire_is_recorded_and_exactly_one_catch_up_runs()
    {
        // Last handled 09:00; the app comes back at 12:10, so 10:00, 11:00 and 12:00 were missed.
        var plan = FirePlanner.Plan(Hourly, Noon.AddHours(-3), TwoHours, Noon.AddMinutes(10));

        Assert.Equal([Noon.AddHours(-2), Noon.AddHours(-1), Noon], plan.Missed);
        Assert.Equal((Noon, true), (plan.Run, plan.IsCatchUp));
        Assert.Equal(Noon, plan.Handled);
    }

    [Fact]
    public void A_missed_fire_outside_the_catch_up_window_is_recorded_but_not_run()
    {
        var plan = FirePlanner.Plan(Hourly, Noon.AddHours(-1).AddMinutes(-1), TimeSpan.FromMinutes(5), Noon.AddMinutes(10));

        Assert.Equal([Noon.AddHours(-1), Noon], plan.Missed);
        Assert.Null(plan.Run);
    }

    [Fact]
    public void An_on_time_fire_wins_over_a_catch_up_for_older_misses()
    {
        var plan = FirePlanner.Plan(Hourly, Noon.AddHours(-2), TwoHours, Noon.AddSeconds(5));

        Assert.Equal([Noon.AddHours(-1)], plan.Missed);
        Assert.Equal((Noon, false), (plan.Run, plan.IsCatchUp));
    }

    [Fact]
    public void Long_outages_record_at_most_the_cap_and_count_the_rest()
    {
        var everyMinute = CronSchedule.Parse("* * * * *", "UTC");

        var plan = FirePlanner.Plan(everyMinute, Noon.AddHours(-1), TimeSpan.Zero, Noon.AddMinutes(5));

        // 65 fires in (11:00, 12:05]; 12:05 runs on time, the other 64 were missed.
        Assert.Equal(FirePlanner.MaxMissedRecorded, plan.Missed.Count);
        Assert.Equal(64 - FirePlanner.MaxMissedRecorded, plan.MissedNotRecorded);
        Assert.Equal(Noon.AddMinutes(4), plan.Missed[^1]);
        Assert.Equal((Noon.AddMinutes(5), false), (plan.Run, plan.IsCatchUp));
    }

    [Fact]
    public void A_tick_never_looks_further_back_than_seven_days()
    {
        var daily = CronSchedule.Parse("0 6 * * *", "UTC");

        var plan = FirePlanner.Plan(daily, Noon.AddDays(-30), TimeSpan.Zero, Noon);

        Assert.Equal(7, plan.Missed.Count + plan.MissedNotRecorded);
    }
}
