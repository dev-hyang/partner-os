using System.Reflection;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.RunLog;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Scheduling.Tests;

/// <summary>
/// PRD S1 US-8: no log entry contains a secret, token or raw message body. Runs the writer with secret-like and
/// message-body inputs (ADR-0009 §6).
/// </summary>
public sealed class RunLogRedactionTests
{
    private const string Body =
        "Hi Jordan, please rotate the webhook signing key before Friday; the merchant portal shows HTTP 500 since the deploy.";

    public static TheoryData<string, string> SecretInputs => new()
    {
        { "Npgsql failed: Host=db;Username=app;Password=hunter2-very-secret;Database=x", "hunter2-very-secret" },
        { "401 from upstream, Authorization: Bearer abc.def-ghi_jkl", "abc.def-ghi_jkl" },
        // Built at runtime so the literal never looks like a real token to secret scanners.
        { "token=" + "gh" + "p_0123456789abcdefghijABCDEFGHIJ012345 rejected", "0123456789abcdefghij" },
        { "key " + "gh" + "p_0123456789abcdefghijABCDEFGHIJ012345 rejected", "0123456789abcdefghij" },
        { "api_key: sk-live-4f9c2a7e1b3d5f60", "sk-live-4f9c2a7e1b3d5f60" },
        { "jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.sflKxwRJSMeKKF2QT4fw invalid", "eyJhbGciOiJIUzI1NiJ9" },
        { "GET https://svc:s3cr3tpass@internal.example.net/api failed", "s3cr3tpass" },
        { "opaque QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo0NTY3ODk= in header", "QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo0NTY3ODk=" },
        { "mail to pat.doe@tailwind.example.com bounced", "pat.doe@tailwind.example.com" },
    };

    [Theory]
    [MemberData(nameof(SecretInputs))]
    public void Secret_like_strings_never_reach_the_log(string exceptionMessage, string secret)
    {
        var (writer, db, run) = NewWriter();

        var stored = writer.SourceFailed(run, "email", new InvalidOperationException(exceptionMessage), retries: 3);

        Assert.DoesNotContain(secret, stored, StringComparison.Ordinal);
        Assert.All(db.RunEvents.Local, e => Assert.DoesNotContain(secret, e.Message, StringComparison.Ordinal));
        Assert.StartsWith("InvalidOperationException", stored, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Unexpected character in item \"" + Body + "\"")]
    [InlineData("Could not map item:\n" + Body)]
    [InlineData("bad value '" + Body + "'")]
    public void A_message_body_inside_an_exception_never_reaches_the_log(string exceptionMessage)
    {
        var (writer, db, run) = NewWriter();

        writer.SourceRetrying(run, "chat", new FormatException(exceptionMessage), attempt: 1);
        writer.SourceFailed(run, "chat", new FormatException(exceptionMessage), retries: 3);

        Assert.All(db.RunEvents.Local, e =>
        {
            Assert.DoesNotContain("rotate the webhook", e.Message, StringComparison.Ordinal);
            Assert.True(e.Message.Length <= LogRedactor.MaxLength + 80);
        });
    }

    [Fact]
    public void The_writer_has_no_method_that_accepts_free_text()
    {
        var methods = typeof(RunEventWriter).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsPrivate);

        var textParameters = methods
            .SelectMany(m => m.GetParameters().Select(p => (Method: m.Name, Parameter: p)))
            .Where(x => x.Parameter.ParameterType == typeof(string) && x.Parameter.Name != "source")
            .Select(x => $"{x.Method}({x.Parameter.Name})")
            .ToList();

        Assert.Empty(textParameters);
    }

    [Fact]
    public void Step_breakdowns_keep_rule_codes_and_turn_anything_else_into_other()
    {
        var (writer, db, run) = NewWriter();
        var breakdown = new Dictionary<string, int> { ["bot_author"] = 2, [Body] = 1, ["zero"] = 0 };

        writer.StepCompleted(run, "mr", new ScanStepReport(ScanSteps.Filter, 12, breakdown));

        var message = Assert.Single(db.RunEvents.Local).Message;
        Assert.Equal("filter: 12 item(s) (bot_author=2, other=1).", message);
    }

    [Fact]
    public void A_source_name_that_is_not_a_code_is_not_logged_verbatim()
    {
        var (writer, db, run) = NewWriter();

        writer.SourceSkipped(run, Body, SkipReason.AlreadyRunning);

        var stored = Assert.Single(db.RunEvents.Local);
        Assert.Equal(("other", RunEventLevel.Warn, "Source skipped: already running."), (stored.Source, stored.Level, stored.Message));
    }

    [Fact]
    public void Classify_and_group_are_logged_as_counts_with_a_warning_when_the_budget_stops_classification()
    {
        var (writer, db, run) = NewWriter();
        var failures = new Dictionary<string, int> { ["HttpRequestException"] = 1, [Body] = 1 };
        var result = new TriageResult(5, 3, 1, 7, true, 1200, 0.01m, 2, 1, 1, failures);

        writer.TriageCompleted(run, "email", result);

        var events = db.RunEvents.Local.ToList();
        Assert.Equal(
            [
                (RunStep.Classify, RunEventLevel.Info,
                    "classify: 5 item(s) (classified=3, error:httprequestexception=1, needs_human=1, not_request=1, other=1, pending=7, tokens=1200)."),
                (RunStep.Group, RunEventLevel.Info, "group: 3 item(s) (linked=1, opened=2)."),
                (RunStep.Classify, RunEventLevel.Warn, "Daily token budget reached: 7 signal(s) wait as pending."),
            ],
            events.Select(e => (e.Step, e.Level, e.Message)));
    }

    [Theory]
    [MemberData(nameof(SecretInputs))]
    public void A_failed_classify_step_logs_the_exception_type_and_never_a_secret_or_body(string exceptionMessage, string secret)
    {
        var (writer, db, run) = NewWriter();

        var described = writer.TriageFailed(run, "email", new HttpRequestException(exceptionMessage));

        var stored = Assert.Single(db.RunEvents.Local);
        Assert.Equal((RunStep.Classify, RunEventLevel.Error), (stored.Step, stored.Level));
        Assert.StartsWith("Classify failed: HttpRequestException", stored.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, stored.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, described, StringComparison.Ordinal);
    }

    [Fact]
    public void Plain_operational_errors_stay_readable()
    {
        Assert.Equal("TimeoutException: The operation has timed out.",
            RunEventWriter.DescribeError(new TimeoutException("The operation has timed out.")));
        Assert.Equal("TimeoutException", RunEventWriter.DescribeError(new TimeoutException(" ")));
    }

    private static (RunEventWriter Writer, SchedulingDbContext Db, ScanRun Run) NewWriter()
    {
        // No database is touched: events are only added to the context.
        var options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql("Host=unused").Options;
        var db = new SchedulingDbContext(options);
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero));
        var run = ScanRun.Start(Workspaces.Default, ScanRun.UserTrigger, ["email"], clock.UtcNow);
        return (new RunEventWriter(db, clock), db, run);
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }
}
