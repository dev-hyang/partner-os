using PartnerOs.Scheduling.Cron;

namespace PartnerOs.Scheduling.Tests;

/// <summary>PRD S1 US-7 and ADR-0009 consequences: time zones, DST in America/Chicago, validation.</summary>
public sealed class CronScheduleTests
{
    private const string Chicago = "America/Chicago";

    [Fact]
    public void The_US7_example_shows_the_next_three_fire_times_in_the_schedule_time_zone()
    {
        var schedule = CronSchedule.Parse("0 8-18/2 * * 1-5", Chicago);
        var friday1700Local = new DateTimeOffset(2026, 12, 18, 17, 0, 0, TimeSpan.FromHours(-6));

        var next = schedule.Next(friday1700Local, 3);

        // Friday 18:00, then Monday 08:00 and 10:00 (Chicago, UTC-6 in December).
        Assert.Equal(
            [
                new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.FromHours(-6)),
                new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.FromHours(-6)),
                new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.FromHours(-6)),
            ],
            next);
    }

    [Fact]
    public void A_fire_time_inside_the_spring_forward_gap_fires_once_right_after_the_gap()
    {
        // 2027-03-14: 02:00 local does not exist in Chicago (clocks jump 02:00 -> 03:00).
        var schedule = CronSchedule.Parse("30 2 * * *", Chicago);
        var before = new DateTimeOffset(2027, 3, 14, 0, 0, 0, TimeSpan.FromHours(-6));

        var fires = schedule.Between(before, before.AddHours(24)).ToList();

        Assert.Equal([new DateTimeOffset(2027, 3, 14, 3, 0, 0, TimeSpan.FromHours(-5))], fires);
    }

    [Fact]
    public void A_fire_time_in_the_repeated_fall_back_hour_fires_once()
    {
        // 2027-11-07: 01:00-02:00 local happens twice in Chicago.
        var schedule = CronSchedule.Parse("30 1 * * *", Chicago);
        var before = new DateTimeOffset(2027, 11, 7, 0, 0, 0, TimeSpan.FromHours(-5));

        var fires = schedule.Between(before, before.AddHours(5)).ToList();

        Assert.Single(fires);
        Assert.Equal(new DateTimeOffset(2027, 11, 7, 1, 30, 0, TimeSpan.FromHours(-5)), fires[0]);
    }

    [Fact]
    public void An_hourly_schedule_has_23_and_25_fires_on_the_DST_days()
    {
        var schedule = CronSchedule.Parse("0 * * * *", Chicago);
        var springDay = new DateTimeOffset(2027, 3, 14, 0, 0, 0, TimeSpan.FromHours(-6));
        var fallDay = new DateTimeOffset(2027, 11, 7, 0, 0, 0, TimeSpan.FromHours(-5));

        Assert.Equal(23, schedule.Between(springDay.AddTicks(-1), springDay.AddHours(23).AddTicks(-1)).Count());
        Assert.Equal(25, schedule.Between(fallDay.AddTicks(-1), fallDay.AddHours(25).AddTicks(-1)).Count());
    }

    [Theory]
    [InlineData("0 8 * 13 *", "Months")]
    [InlineData("61 * * * *", "Minutes")]
    [InlineData("0 25 * * *", "Hours")]
    [InlineData("0 8 * * 1-9", "Days of week")]
    public void An_invalid_cron_expression_is_refused_with_a_message_that_names_the_field(string cron, string field)
    {
        Assert.False(CronSchedule.TryParse(cron, Chicago, out var schedule, out var error));
        Assert.Null(schedule);
        Assert.Contains(field, error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("0 8 * *")]
    [InlineData("0 0 8 * * *")]
    [InlineData("")]
    public void Only_five_field_expressions_are_accepted(string cron)
    {
        Assert.False(CronSchedule.TryParse(cron, Chicago, out _, out var error));
        Assert.Contains("5 fields", error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_time_zone_is_refused()
    {
        Assert.False(CronSchedule.TryParse("0 8 * * *", "Mars/Olympus", out _, out var error));
        Assert.Contains("time zone", error, StringComparison.Ordinal);
    }
}
