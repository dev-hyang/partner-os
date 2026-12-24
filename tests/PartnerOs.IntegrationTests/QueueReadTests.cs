using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// The review queue's read side over a real scan (ADR-0019 §1, condition 3; PRD §5.3): order, keyset paging,
/// filters, the detail view, and model output re-identified locally.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class QueueReadTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [GeneratedRegex(@"\[(PERSON|EMAIL|CUSTOMER|HOST|ID|URL|PROJECT)_[0-9]+")]
    private static partial Regex MappedToken();

    [Fact]
    public async Task Pages_cover_every_open_candidate_once_most_urgent_first()
    {
        var workspace = Guid.NewGuid();
        await using var services = await ScannedAsync(workspace);
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<QueueReader>();
        var total = await scope.ServiceProvider.GetRequiredService<TriageDbContext>().Candidates
            .CountAsync(c => c.WorkspaceId == workspace && c.State == CandidateState.Open, Ct);

        var seen = new List<QueueItem>();
        QueueCursor? after = null;
        do
        {
            var page = await queue.ListAsync(workspace, new QueueFilter(null, null, null, null, null, null, 4), after, CandidateState.Open, Ct);
            Assert.True(page.Items.Count <= 4);
            seen.AddRange(page.Items);
            Assert.True(QueueCursor.TryDecode(page.NextCursor, out after));
        }
        while (after is not null);

        Assert.True(total > 4);
        Assert.Equal(total, seen.Count);
        Assert.Equal(total, seen.Select(i => i.Id).Distinct().Count());
        var ranks = seen.Select(i => Candidate.Rank(i.Urgency)).ToList();
        Assert.Equal(ranks.OrderDescending(), ranks);
        Assert.All(seen, i => Assert.False(string.IsNullOrEmpty(i.Title)));
    }

    [Fact]
    public async Task Newest_first_pages_by_the_latest_message_not_by_the_last_update()
    {
        var workspace = Guid.NewGuid();
        await using var services = await ScannedAsync(workspace);
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<QueueReader>();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var received = await triage.Classifications.Where(c => c.WorkspaceId == workspace).ToDictionaryAsync(c => c.SignalId, c => c.ReceivedAt, Ct);
        var open = await triage.Candidates.Where(c => c.WorkspaceId == workspace && c.State == CandidateState.Open).ToListAsync(Ct);

        var seen = new List<QueueItem>();
        QueueCursor? after = null;
        do
        {
            var page = await queue.ListAsync(
                workspace, new QueueFilter(null, null, null, null, null, null, 4, QueueSort.Newest), after, CandidateState.Open, Ct);
            seen.AddRange(page.Items);
            Assert.True(QueueCursor.TryDecode(page.NextCursor, out after));
        }
        while (after is not null);

        Assert.Equal(open.Count, seen.Select(i => i.Id).Distinct().Count());
        Assert.Equal(open.Count, seen.Count);
        var times = seen.Select(i => i.LatestMessageAt).ToList();
        Assert.Equal(times.OrderDescending(), times);
        Assert.True(times.Distinct().Count() > 1);
        Assert.All(open, c => Assert.Equal(c.SignalIds.Max(id => received[id]), seen.Single(i => i.Id == c.Id).LatestMessageAt));
    }

    [Fact]
    public void A_cursor_continues_only_the_order_it_came_from()
    {
        Assert.True(QueueCursor.TryDecode(new QueueCursor(null, DateTimeOffset.UnixEpoch, Guid.NewGuid()).Encode(), out var newest));
        Assert.True(QueueCursor.TryDecode(new QueueCursor(3, DateTimeOffset.UnixEpoch, Guid.NewGuid()).Encode(), out var urgent));

        Assert.True(newest!.Fits(QueueSort.Newest) && !newest.Fits(QueueSort.Urgency));
        Assert.True(urgent!.Fits(QueueSort.Urgency) && !urgent.Fits(QueueSort.Newest));
    }

    [Fact]
    public async Task Filters_narrow_by_needs_human_and_source()
    {
        var workspace = Guid.NewGuid();
        await using var services = await ScannedAsync(workspace);
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<QueueReader>();

        var routed = await queue.ListAsync(workspace, new QueueFilter(null, null, null, true, null, null, 100), null, CandidateState.Open, Ct);
        var chat = await queue.ListAsync(workspace, new QueueFilter(null, null, null, null, "chat", null, 100), null, CandidateState.Open, Ct);

        Assert.NotEmpty(routed.Items);
        Assert.All(routed.Items, i => Assert.True(i.NeedsHuman && i.Reasons.Count > 0));
        Assert.NotEmpty(chat.Items);
        Assert.All(chat.Items, i => Assert.Contains("chat", i.Sources));
    }

    [Fact]
    public async Task Detail_shows_raw_signals_and_restores_mapped_tokens_in_model_output()
    {
        var workspace = Guid.NewGuid();
        await using var services = await ScannedAsync(workspace);
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<QueueReader>();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var tokenized = await triage.Classifications
            .Where(c => c.WorkspaceId == workspace && c.Summary != null && c.Summary.Contains("[PERSON_"))
            .FirstAsync(Ct);
        var candidate = await triage.Candidates.FirstAsync(c => c.WorkspaceId == workspace && c.SignalIds.Contains(tokenized.SignalId), Ct);

        var detail = await queue.FindAsync(workspace, candidate.Id, Ct);

        var shown = Assert.Single(detail!.Signals, s => s.Id == tokenized.SignalId);
        Assert.False(string.IsNullOrEmpty(shown.Body));
        Assert.DoesNotMatch(MappedToken(), shown.Summary!);
        Assert.NotEqual(tokenized.Summary, shown.Summary);
        Assert.Equal(candidate.SignalIds.Count, detail.Signals.Count);
        Assert.Null(await queue.FindAsync(Guid.NewGuid(), candidate.Id, Ct));
    }

    [Fact]
    public async Task Capabilities_follow_the_member_role()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        await Db.ScalarAsync(db.ConnectionString,
            "INSERT INTO access.members (workspace_id, user_id, role, joined_at) VALUES (@w, 'viewer-1', 'viewer', now())", ("w", workspace));
        await using var scope = services.CreateAsyncScope();
        var authorizer = scope.ServiceProvider.GetRequiredService<IAuthorizer>();

        var view = await authorizer.CheckAsync("viewer-1", workspace, Capabilities.ViewQueue, Ct);
        var act = await authorizer.CheckAsync("viewer-1", workspace, Capabilities.ActOnItems, Ct);
        var stranger = await authorizer.CheckAsync("someone", workspace, Capabilities.ViewQueue, Ct);

        Assert.True(view.Allowed);
        Assert.Equal((false, "Requires Member"), (act.Allowed, act.Reason));
        Assert.False(stranger.Allowed);
    }

    private async Task<ServiceProvider> ScannedAsync(Guid workspace)
    {
        var services = TestServices.BuildWithSources(db.ConnectionString, settings: new() { ["Triage:CatalogPath"] = RepoPaths.Catalog });
        await using var scope = services.CreateAsyncScope();
        var summary = await scope.ServiceProvider.GetRequiredService<IScanService>().RunAsync(new ScanNowRequest(workspace, []), Ct);
        Assert.Equal("succeeded", summary.Status);
        return services;
    }
}
