using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Intake.Contracts;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.Runs;

namespace PartnerOs.IntegrationTests;

/// <summary>Runs end to end against Postgres: run log, advisory locks, partial failure (ADR-0009, PRD S1 US-7, US-8).</summary>
[Trait("Category", "Integration")]
public sealed class ScanRunTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scan_now_runs_every_source_and_writes_counts_cursors_and_a_step_timeline()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        using var listener = TraceListener.Start();

        var summary = await RunAsync(services, workspace);

        Assert.Equal(("user", "succeeded"), (summary.Trigger, summary.Status));
        Assert.Equal(["chat", "email", "mr", "tracker"], summary.Sources.Select(s => s.Source));
        Assert.Equal(86, summary.Sources.Sum(s => s.Fetched));
        Assert.Equal(9, summary.Sources.Sum(s => s.Filtered));

        var (rows, events) = await ReadRunAsync(services, summary.RunId);
        Assert.All(rows, r => Assert.NotNull(r.CursorAfter));
        Assert.Contains(events, e => e.Step == RunStep.Filter && e.Source == "mr" && e.Message.Contains("bot_author=3", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Message == "Run finished: succeeded.");
        Assert.All(events, e => Assert.False(string.IsNullOrEmpty(e.TraceId)));
    }

    [Fact]
    public async Task No_run_event_contains_any_fixture_body_text()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        var summary = await RunAsync(services, workspace);

        var (_, events) = await ReadRunAsync(services, summary.RunId);
        var bodies = await FixtureBodySnippets();

        Assert.All(events, e => Assert.DoesNotContain(bodies, b => e.Message.Contains(b, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_source_another_run_holds_is_skipped_and_recorded_as_already_running()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        await using var holder = services.CreateAsyncScope();
        var locks = holder.ServiceProvider.GetRequiredService<ISourceLockProvider>();
        await using var held = await locks.TryAcquireAsync(workspace, "email", Ct);
        Assert.NotNull(held);

        var partlyBlocked = await RunAsync(services, workspace);
        var fullyBlocked = await RunAsync(services, workspace, "email");

        Assert.Equal("succeeded", partlyBlocked.Status);
        Assert.Equal(("skipped", "already running"), partlyBlocked.Sources.Where(s => s.Source == "email").Select(s => (s.Status, s.Error)).Single());
        Assert.Equal("skipped", fullyBlocked.Status);
        Assert.Null(await locks.TryAcquireAsync(workspace, "email", Ct));
    }

    [Fact]
    public async Task One_failing_source_makes_the_run_partial_with_its_error_and_retries()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString, s =>
        {
            var real = s.Single(d => d.ServiceType == typeof(ISourceScanner));
            s.Remove(real);
            s.AddScoped<ISourceScanner>(p => new FailingScanner(
                (ISourceScanner)ActivatorUtilities.CreateInstance(p, real.ImplementationType!), failSource: "chat"));
        });

        var summary = await RunAsync(services, workspace);

        Assert.Equal("partial", summary.Status);
        var chat = summary.Sources.Single(s => s.Source == "chat");
        Assert.Equal(("failed", 3), (chat.Status, chat.Retries));
        Assert.Equal("TimeoutException: Upstream timed out (token=[redacted])", chat.Error);
        Assert.All(summary.Sources.Where(s => s.Source != "chat"), s => Assert.Equal("succeeded", s.Status));
    }

    [Fact]
    public async Task An_unknown_source_is_recorded_as_not_configured()
    {
        await using var services = TestServices.BuildWithSources(db.ConnectionString);

        var summary = await RunAsync(services, Guid.NewGuid(), "pager");

        Assert.Equal("skipped", summary.Status);
        Assert.Equal(("skipped", "not configured"), (summary.Sources[0].Status, summary.Sources[0].Error));
    }

    private static async Task<ScanRunSummary> RunAsync(ServiceProvider services, Guid workspace, params string[] sources)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IScanService>()
            .RunAsync(new ScanNowRequest(workspace, sources), Ct);
    }

    private static async Task<(List<ScanRunSource> Rows, List<ScanRunEvent> Events)> ReadRunAsync(ServiceProvider services, Guid runId)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var rows = await context.RunSources.Where(s => s.RunId == runId).ToListAsync(Ct);
        var events = await context.RunEvents.Where(e => e.RunId == runId).OrderBy(e => e.Id).ToListAsync(Ct);
        return (rows, events);
    }

    /// <summary>The first 25 characters of every fixture body: enough to spot a leaked body.</summary>
    private static async Task<List<string>> FixtureBodySnippets()
    {
        var snippets = new List<string>();
        foreach (var source in new[] { "email", "chat", "tracker", "mr" })
        {
            var page = await new Intake.Fixtures.FixtureSource(
                source, Path.Combine(RepoPaths.Sources, $"{source}.json"), new SharedKernel.SystemClock(), 100).PollAsync(null, Ct);
            snippets.AddRange(page.Signals.Select(s => s.Body.Length > 25 ? s.Body[..25] : s.Body).Where(b => b.Length >= 10));
        }

        return snippets;
    }

    private sealed class FailingScanner(ISourceScanner inner, string failSource) : ISourceScanner
    {
        public IReadOnlyList<string> Sources => inner.Sources;

        public Task<SourceScanResult> ScanAsync(SourceScanRequest request, CancellationToken cancellationToken) =>
            request.Source == failSource
                ? throw new TimeoutException("Upstream timed out (token=abc123secret)\nat line 2 with \"Hi Jordan, body\"")
                : inner.ScanAsync(request, cancellationToken);
    }
}

/// <summary>Stands in for the OpenTelemetry SDK, so spans (and trace ids on run events) exist in tests.</summary>
internal static class TraceListener
{
    public static ActivityListener Start()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == SharedKernel.PartnerOsTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
