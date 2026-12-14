using PartnerOs.Scheduling.Domain;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Tests;

public sealed class ScanRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_started_run_is_running_and_can_finish_as_partial()
    {
        var run = ScanRun.Start(Workspaces.Default, ScanRun.UserTrigger, ["email", "chat", "email"], Now);

        run.Finish(ScanRunStatus.Partial, Now.AddMinutes(1));

        Assert.Equal(ScanRunStatus.Partial, run.Status);
        Assert.Equal(["email", "chat"], run.Sources);
        Assert.Equal(Now.AddMinutes(1), run.EndedAt);
    }

    [Fact]
    public void An_overlapping_trigger_is_recorded_as_skipped_with_its_reason()
    {
        var scheduleId = Guid.NewGuid();

        var run = ScanRun.Skip(Workspaces.Default, ScanRun.ScheduleTrigger(scheduleId), ["email"], "already running", Now);

        Assert.Equal(ScanRunStatus.Skipped, run.Status);
        Assert.Equal("already running", run.Reason);
        Assert.Equal($"schedule:{scheduleId}", run.Trigger);
        Assert.Equal(Now, run.EndedAt);
    }

    [Theory]
    [InlineData("Running")]
    [InlineData("Skipped")]
    [InlineData("Missed")]
    public void A_started_run_cannot_finish_with_a_non_final_status(string status)
    {
        var run = ScanRun.Start(Workspaces.Default, ScanRun.UserTrigger, ["email"], Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => run.Finish(Enum.Parse<ScanRunStatus>(status), Now));
    }

    [Fact]
    public void A_finished_run_cannot_finish_again()
    {
        var run = ScanRun.Start(Workspaces.Default, ScanRun.UserTrigger, ["email"], Now);
        run.Finish(ScanRunStatus.Succeeded, Now);

        Assert.Throws<InvalidOperationException>(() => run.Finish(ScanRunStatus.Failed, Now));
    }

    [Fact]
    public void Run_event_messages_are_capped()
    {
        var evt = ScanRunEvent.Create(Workspaces.Default, Guid.NewGuid(), Now, RunEventLevel.Error, RunStep.Poll, "email", new string('m', 900), null);

        Assert.Equal(ScanRunEvent.MaxMessageLength, evt.Message.Length);
    }
}
