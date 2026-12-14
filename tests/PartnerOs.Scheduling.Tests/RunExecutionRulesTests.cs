using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Tests;

/// <summary>ADR-0009 §7: partial failure is a status; at most 3 retries per source; cancellation is not retried.</summary>
public sealed class RunExecutionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(new[] { "Succeeded", "Succeeded" }, "Succeeded")]
    [InlineData(new[] { "Succeeded", "Failed" }, "Partial")]
    [InlineData(new[] { "Failed", "Failed" }, "Failed")]
    [InlineData(new string[0], "Succeeded")]
    public void The_run_status_follows_its_sources(string[] sources, string expected)
    {
        var outcomes = sources.Select(Enum.Parse<ScanRunSourceStatus>).ToList();

        Assert.Equal(Enum.Parse<ScanRunStatus>(expected), RunStatusRules.Final(outcomes));
    }

    [Fact]
    public async Task A_source_is_retried_at_most_three_times_and_each_retry_is_reported()
    {
        var reported = new List<int>();
        var retry = new SourceRetry(new SchedulingOptions { RetryBaseDelay = TimeSpan.Zero }, (_, attempt) => reported.Add(attempt));
        var calls = 0;

        await Assert.ThrowsAsync<TimeoutException>(async () => await retry.ExecuteAsync<int>(
            _ => { calls++; throw new TimeoutException(); }, TestContext.Current.CancellationToken));

        Assert.Equal((4, 3), (calls, retry.Retries));
        Assert.Equal([1, 2, 3], reported); // the attempt that failed
    }

    [Fact]
    public async Task A_retry_that_succeeds_counts_the_failed_attempts()
    {
        var retry = new SourceRetry(new SchedulingOptions { RetryBaseDelay = TimeSpan.Zero }, (_, _) => { });
        var calls = 0;

        var result = await retry.ExecuteAsync(
            _ => ++calls < 3 ? throw new IOException() : ValueTask.FromResult(42), TestContext.Current.CancellationToken);

        Assert.Equal((42, 2), (result, retry.Retries));
    }

    [Fact]
    public async Task Cancellation_is_not_retried()
    {
        var retry = new SourceRetry(new SchedulingOptions { RetryBaseDelay = TimeSpan.Zero }, (_, _) => { });

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await retry.ExecuteAsync<int>(
            _ => throw new OperationCanceledException(), TestContext.Current.CancellationToken));

        Assert.Equal(0, retry.Retries);
    }

    [Fact]
    public void A_source_row_records_counts_cursors_and_retries_once()
    {
        var row = ScanRunSource.Begin(Workspaces.Default, Guid.NewGuid(), "email", cursorBefore: null);

        row.Succeed(new SourceCounts(15, 3, 12, 1, 0), "0", "15", retries: 1);

        Assert.Equal((ScanRunSourceStatus.Succeeded, "0", "15", 12, 1), (row.Status, row.CursorBefore, row.CursorAfter, row.New, row.Retries));
        Assert.Throws<InvalidOperationException>(() => row.Fail("x", 0));
    }

    [Fact]
    public void A_failed_source_keeps_its_cursor_and_caps_the_error()
    {
        var row = ScanRunSource.Begin(Workspaces.Default, Guid.NewGuid(), "chat", cursorBefore: "5");

        row.Fail(new string('x', 900), retries: 3);

        Assert.Equal((ScanRunSourceStatus.Failed, "5", 3), (row.Status, row.CursorAfter, row.Retries));
        Assert.Equal(ScanRunSource.MaxErrorLength, row.Error!.Length);
    }

    [Fact]
    public void A_missed_run_is_closed_and_belongs_to_its_fire_time()
    {
        var schedule = Guid.NewGuid();

        var run = ScanRun.Missed(Workspaces.Default, schedule, ["email"], Now.AddHours(-1), Now);

        Assert.Equal((ScanRunStatus.Missed, $"schedule:{schedule}", Now.AddHours(-1), Now),
            (run.Status, run.Trigger, run.ScheduledFor, run.EndedAt));
    }

    [Fact]
    public void Run_parameters_are_kept_for_a_retry_with_the_same_parameters()
    {
        var original = Guid.NewGuid();
        var parameters = new RunParameters(Workspaces.Default, ScanRun.UserTrigger, ["email"], TimeSpan.FromDays(2), RetryOf: original);

        var run = ScanRun.Start(parameters, Now);

        Assert.Equal((TimeSpan.FromDays(2), original), (run.LookBack, run.RetryOf));
    }

    [Fact]
    public void A_schedule_remembers_only_the_newest_fire()
    {
        var schedule = ScanSchedule.Create(Workspaces.Default, "s", "0 * * * *", "UTC", ["email"], TimeSpan.Zero, TimeSpan.Zero, "user:lead", Now);

        Assert.Equal(Now, schedule.FiresAfter);
        schedule.RecordFired(Now.AddHours(2));
        schedule.RecordFired(Now.AddHours(1));

        Assert.Equal(Now.AddHours(2), schedule.FiresAfter);
    }
}
