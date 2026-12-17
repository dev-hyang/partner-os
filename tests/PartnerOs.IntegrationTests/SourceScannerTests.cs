using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>The ingest step against Postgres: cursors, idempotency, filter reasons, look-back (PRD S1 §5.2, §8).</summary>
[Trait("Category", "Integration")]
public sealed class SourceScannerTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_first_scan_stores_every_item_with_its_filter_decision_and_moves_the_cursor()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString);

        var result = await ScanAsync(services, workspace, "email");

        Assert.Equal((null, "26", 26, 26), (result.CursorBefore, result.CursorAfter, result.Fetched, result.Fetched - result.Unchanged));
        Assert.Equal((3, 23), (result.Filtered, result.New));
        Assert.Equal(["poll", "filter", "embed"], result.Steps.Select(s => s.Step));

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();
        var signals = await context.Signals.Where(s => s.WorkspaceId == workspace).ToListAsync(Ct);
        Assert.Equal(26, signals.Count);
        Assert.Equal(("drop", "auto_reply"), signals.Where(s => s.SourceId == "e06").Select(s => (s.FilterDecision, s.FilterReason)).Single());
        Assert.Equal(("keep", null), signals.Where(s => s.SourceId == "e01").Select(s => (s.FilterDecision, s.FilterReason)).Single());

        var embedded = await context.SignalEmbeddings.Where(e => e.WorkspaceId == workspace).CountAsync(Ct);
        Assert.Equal(23, embedded);
    }

    [Fact]
    public async Task Scanning_again_creates_no_duplicates_even_from_the_start()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        await ScanAsync(services, workspace, "chat");

        var again = await ScanAsync(services, workspace, "chat");
        Assert.Equal((0, 0, "27"), (again.Fetched, again.New, again.CursorAfter));

        // Reset the cursor: every item is polled again and recognised as already stored.
        await Db.ScalarAsync(db.ConnectionString,
            "UPDATE intake.source_cursors SET cursor = NULL WHERE workspace_id = @w", ("w", workspace));
        var fromStart = await ScanAsync(services, workspace, "chat");

        Assert.Equal((27, 27, 0), (fromStart.Fetched, fromStart.Unchanged, fromStart.New));
        var stored = await Db.ScalarAsync(db.ConnectionString,
            "SELECT count(*) FROM intake.signals WHERE workspace_id = @w", ("w", workspace));
        Assert.Equal(27L, stored);
    }

    [Fact]
    public async Task The_look_back_window_limits_only_the_first_scan()
    {
        var workspace = Guid.NewGuid();
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero));
        await using var services = TestServices.BuildWithSources(db.ConnectionString, s => s.AddSingleton<IClock>(clock));

        var result = await ScanAsync(services, workspace, "tracker", lookBack: TimeSpan.FromDays(2));

        // Tracker fixtures run from 7 to 11 December; only items from 10 December on are inside the window.
        var expectedInside = await CountTrackerItemsSince(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(22, result.Fetched);
        Assert.Equal(expectedInside, result.New + result.Steps.Single(s => s.Step == "filter").Breakdown.Values.Sum());
        Assert.Equal(22 - expectedInside, result.Steps.Single(s => s.Step == "poll").Breakdown["outside_lookback"]);
        Assert.Equal("22", result.CursorAfter);
    }

    internal static async Task<SourceScanResult> ScanAsync(
        ServiceProvider services, Guid workspace, string source, TimeSpan? lookBack = null)
    {
        await using var scope = services.CreateAsyncScope();
        var scanner = scope.ServiceProvider.GetRequiredService<ISourceScanner>();
        return await scanner.ScanAsync(new SourceScanRequest(workspace, source, lookBack), Ct);
    }

    private static async Task<int> CountTrackerItemsSince(DateTimeOffset since)
    {
        var page = await new Intake.Fixtures.FixtureSource(
                "tracker", Path.Combine(RepoPaths.Sources, "tracker.json"), new SystemClock(), 100)
            .PollAsync(null, Ct);
        return page.Signals.Count(s => s.ReceivedAt >= since);
    }
}

internal sealed class MutableClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}
