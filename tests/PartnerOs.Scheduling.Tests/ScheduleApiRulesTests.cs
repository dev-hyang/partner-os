using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Runs;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Tests;

/// <summary>The schedules and run log rules behind the API (PRD S1 §5.4, US-7, US-8).</summary>
public sealed class ScheduleApiRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    private static readonly string[] Configured = ["chat", "email"];

    [Theory]
    [InlineData("", "0 8 * * 1-5", "America/Chicago", "name:")]
    [InlineData("Morning", "0 8 * *", "America/Chicago", "cron:")]
    [InlineData("Morning", "0 25 * * *", "America/Chicago", "cron:")]
    [InlineData("Morning", "0 8 * * 1-5", "Mars/Olympus", "timeZone:")]
    public void An_invalid_spec_names_the_field(string name, string cron, string timeZone, string field)
    {
        var problem = Spec(name, cron, timeZone).Problem(Configured);

        Assert.StartsWith(field, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_sources_and_out_of_range_windows_are_refused()
    {
        Assert.StartsWith("sources:", (Spec() with { Sources = ["fax"] }).Problem(Configured), StringComparison.Ordinal);
        Assert.StartsWith("lookBackMinutes:", (Spec() with { LookBack = TimeSpan.Zero }).Problem(Configured), StringComparison.Ordinal);
        Assert.StartsWith("catchUpMinutes:", (Spec() with { CatchUpWindow = TimeSpan.FromDays(2) }).Problem(Configured), StringComparison.Ordinal);
        Assert.Null(Spec().Problem(Configured));
    }

    [Fact]
    public void Re_enabling_restarts_the_fire_cursor_so_paused_fires_are_not_missed_but_a_rename_keeps_it()
    {
        var schedule = ScanSchedule.Create(Guid.NewGuid(), Spec(), "lead", Now.AddDays(-3));
        schedule.RecordFired(Now.AddDays(-2));

        schedule.Update(Spec() with { Name = "Renamed" }, "lead", Now.AddDays(-1));
        var afterRename = schedule.FiresAfter;
        schedule.Update(Spec() with { Name = "Renamed", Enabled = false }, "lead", Now.AddHours(-1));
        schedule.Update(Spec() with { Name = "Renamed" }, "lead", Now);

        Assert.Equal(Now.AddDays(-2), afterRename);
        Assert.Equal(Now, schedule.FiresAfter);
        Assert.Equal((3, Now.AddDays(-2)), (schedule.Revision, schedule.LastFiredAt));
    }

    [Theory]
    [InlineData(ScanRunStatus.Failed, true, true)]
    [InlineData(ScanRunStatus.Partial, true, true)]
    [InlineData(ScanRunStatus.Cancelled, true, false)]
    [InlineData(ScanRunStatus.Succeeded, false, false)]
    internal void Retry_and_acknowledge_follow_the_status(ScanRunStatus status, bool retry, bool acknowledge)
    {
        var run = ScanRun.Start(new RunParameters(Guid.NewGuid(), "user", ["email"], TimeSpan.FromHours(2)), Now);
        run.Finish(status, Now);

        Assert.Equal((retry, acknowledge), (run.CanRetry, run.Acknowledge(Now)));
        Assert.False(run.Acknowledge(Now));
        var retryWith = run.RetryParameters();
        Assert.Equal(["email"], retryWith.Sources);
        Assert.Equal((TimeSpan.FromHours(2), run.Id, "user"), (retryWith.LookBack, retryWith.RetryOf, retryWith.Trigger));
    }

    [Fact]
    public void Cancel_reaches_only_a_run_that_is_executing_here()
    {
        var cancellations = new RunCancellation();
        var runId = Guid.NewGuid();
        Assert.False(cancellations.Cancel(runId));

        using (var registration = cancellations.Register(runId, CancellationToken.None))
        {
            Assert.True(cancellations.IsRunning(runId));
            Assert.True(cancellations.Cancel(runId));
            Assert.True(registration.Token.IsCancellationRequested);
        }

        Assert.False(cancellations.IsRunning(runId));
        Assert.False(cancellations.Cancel(runId));
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("99999999999999999999_00000000000000000000000000000001")]
    [InlineData("123_xyz")]
    public void A_bad_run_cursor_is_refused(string cursor) => Assert.False(TimeCursor.TryDecode(cursor, out _));

    [Fact]
    public void No_cursor_means_the_first_page() => Assert.True(TimeCursor.TryDecode(null, out var before) && before is null);

    private static ScheduleSpec Spec(string name = "Morning", string cron = "0 8 * * 1-5", string timeZone = "America/Chicago") =>
        new(name, cron, timeZone, ["email"], TimeSpan.FromHours(4), TimeSpan.FromHours(1), Enabled: true);
}
