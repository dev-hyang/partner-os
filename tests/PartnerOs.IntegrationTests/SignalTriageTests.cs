using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// Classify and group inside a scan (ADR-0017; PRD S1 §5.2 steps 4–6, US-1, US-2, US-8, §8 cost), end to end over the
/// synthetic fixtures with the fake classifier.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SignalTriageTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_scan_classifies_every_kept_signal_and_groups_each_into_exactly_one_candidate()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build();

        var summary = await ScanAsync(services, workspace);

        Assert.Equal("succeeded", summary.Status);
        var (classifications, candidates, _) = await ReadAsync(services, workspace);
        var kept = summary.Sources.Sum(s => s.New);
        Assert.Equal(kept, classifications.Count);
        // The fake answers "request" for everything, so the short golden signals are routed by the CR-008 rules, and
        // the one mostly-diff note is not sent at all (ADR-0018 §5).
        var tooLittle = classifications.Where(c => c.Status == TriageStatus.NeedsHuman).ToList();
        Assert.NotEmpty(tooLittle);
        Assert.All(tooLittle, c => Assert.True(c.Reason!.StartsWith("insufficient_info:", StringComparison.Ordinal) || c.Reason == "code_heavy", c.Reason));
        Assert.Single(tooLittle, c => c.Reason == "code_heavy");
        Assert.Equal(1, classifications.Count(c => c.SecretsShared > 0));
        Assert.All(classifications.Except(tooLittle), c => Assert.Equal(TriageStatus.Classified, c.Status));
        Assert.All(classifications, c => Assert.Equal(ClassifierPrompt.Version, c.PromptVersion));

        var grouped = candidates.SelectMany(c => c.SignalIds).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(classifications.Select(c => c.SignalId).Order(), grouped.Order());
        Assert.All(candidates.Where(c => !c.NeedsHuman), c => Assert.Equal(("question", "normal"), (c.PrimaryType, c.Urgency)));
        Assert.Equal(tooLittle.Count, candidates.Count(c => c.NeedsHuman && c.Urgency is null));

        var events = await EventsAsync(services, summary.RunId);
        Assert.Contains(events, e => e.Step == RunStep.Classify && e.Message.StartsWith("classify:", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Step == RunStep.Group && e.Message.Contains("opened=", StringComparison.Ordinal));

        // ADR-0018 §6, §8: counts in the run log, values only in the workspace's map, never in the log.
        var redacted = string.Join("\n", events.Where(e => e.Message.StartsWith("redacted:", StringComparison.Ordinal)).Select(e => e.Message));
        Assert.Contains("person=", redacted, StringComparison.Ordinal);
        Assert.Contains("secret=", redacted, StringComparison.Ordinal);
        var mapped = await Db.ScalarAsync(db.ConnectionString, "SELECT count(*) FROM triage.redaction_map WHERE workspace_id = @w", ("w", workspace));
        Assert.True((long)mapped! > 10);
        Assert.DoesNotContain(events, e => e.Message.Contains("Northwind", StringComparison.Ordinal) || e.Message.Contains("10.42.7.19", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_scan_adds_no_classification_candidate_or_relation_twice()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build();
        await ScanAsync(services, workspace);
        var first = await ReadAsync(services, workspace);

        await ScanAsync(services, workspace);
        await using (var scope = services.CreateAsyncScope())
        {
            var ids = first.Classifications.Select(c => c.SignalId).ToList();
            await scope.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, ids, Ct);
        }

        var second = await ReadAsync(services, workspace);
        Assert.Equal(
            (first.Classifications.Count, first.Candidates.Count, first.Relations),
            (second.Classifications.Count, second.Candidates.Count, second.Relations));
    }

    [Fact]
    public async Task Over_the_daily_budget_signals_wait_as_pending_and_are_classified_once_budget_allows()
    {
        var workspace = Guid.NewGuid();
        var budget = new Dictionary<string, string?> { ["Triage:DailyTokenBudget"] = "250" };
        await using var services = Build(FakeVariant.Metered(100), budget);

        var summary = await ScanAsync(services, workspace, "email");

        var classifications = (await ReadAsync(services, workspace)).Classifications;
        Assert.Equal(3, classifications.Count(c => c.Status != TriageStatus.Pending));
        Assert.Equal(summary.Sources[0].New - 3, classifications.Count(c => c.Status == TriageStatus.Pending));
        Assert.Equal(300, summary.Tokens);
        var events = await EventsAsync(services, summary.RunId);
        Assert.Contains(events, e => e.Level == RunEventLevel.Warn && e.Message.StartsWith("Daily token budget reached", StringComparison.Ordinal));

        await using var larger = Build(FakeVariant.Metered(100), new() { ["Triage:DailyTokenBudget"] = "0" });
        await using var scope = larger.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, [], Ct);

        Assert.Equal((summary.Sources[0].New - 3, 0, false), (result.Sent, result.Pending, result.BudgetReached));
    }

    [Fact]
    public async Task Two_overlapping_triage_passes_over_one_backlog_classify_each_signal_exactly_once()
    {
        var workspace = Guid.NewGuid();
        await using (var down = Build(new FailingChatClient(), new() { ["Triage:MaxAttempts"] = "5" }))
        {
            await ScanAsync(down, workspace, "chat");
        }

        using var counting = new CountingChatClient();
        await using var services = Build(counting);
        var backlog = (await ReadAsync(services, workspace)).Classifications.Count;
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();

        var results = await Task.WhenAll(
            first.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, [], Ct),
            second.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, [], Ct));

        Assert.Equal(backlog, counting.Calls);
        Assert.Equal(backlog, results.Sum(r => r.Classified + r.NeedsHuman));
        var (classifications, candidates, _) = await ReadAsync(services, workspace);
        Assert.DoesNotContain(classifications, c => c.Status == TriageStatus.Pending);
        var grouped = candidates.SelectMany(c => c.SignalIds).ToList();
        Assert.Equal(backlog, grouped.Count);
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
    }

    [Fact]
    public async Task A_failing_model_call_keeps_the_signal_pending_then_sends_it_to_a_human_after_the_last_attempt()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build(new FailingChatClient(), new() { ["Triage:MaxAttempts"] = "2" });

        var summary = await ScanAsync(services, workspace, "email");

        Assert.Equal("succeeded", summary.Status);
        var first = await ReadAsync(services, workspace);
        Assert.All(first.Classifications, c => Assert.Equal(TriageStatus.Pending, c.Status));
        Assert.Single(first.Classifications, c => c.Attempts == 1 && c.LastError == nameof(HttpRequestException));
        Assert.Empty(first.Candidates);

        await using var scope = services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, [], Ct);

        Assert.Equal((0, 1, 1), (result.Sent, result.NeedsHuman, result.Failures[nameof(HttpRequestException)]));
        var (classifications, candidates, _) = await ReadAsync(services, workspace);
        var sent = Assert.Single(classifications, c => c.Status == TriageStatus.NeedsHuman);
        Assert.Equal($"error:{nameof(HttpRequestException)}", sent.Reason);
        var candidate = Assert.Single(candidates);
        Assert.Equal([sent.SignalId], candidate.SignalIds);
        Assert.Equal((true, (string?)null), (candidate.NeedsHuman, candidate.Urgency));
    }

    [Fact]
    public async Task A_signal_judged_a_duplicate_joins_the_candidate_that_holds_the_signal_it_duplicates()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build(FakeVariant.NamingFirstCandidateAsDuplicate());

        var summary = await ScanAsync(services, workspace);

        var (classifications, candidates, relations) = await ReadAsync(services, workspace);
        var duplicates = classifications.Where(c => c.DuplicateOf is not null).ToList();
        Assert.NotEmpty(duplicates);
        Assert.All(duplicates, d => Assert.Contains(
            candidates, c => c.SignalIds.Contains(d.SignalId) && c.SignalIds.Contains(d.DuplicateOf!.Value)));
        var grouped = candidates.SelectMany(c => c.SignalIds).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(summary.Sources.Sum(s => s.New), grouped.Count);
        // One duplicate relation per (candidate, target): two members naming the same target share it.
        await using var scope = services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<TriageDbContext>().Relations
            .Where(r => r.WorkspaceId == workspace && r.Kind == RelationKind.Duplicate).ToListAsync(Ct);
        Assert.All(duplicates, d => Assert.Contains(stored, r =>
            r.RelatedRef == Relation.SignalRef(d.DuplicateOf!.Value) && candidates.Single(c => c.Id == r.CandidateId).SignalIds.Contains(d.SignalId)));
        Assert.True(relations >= stored.Count);
    }

    [Fact]
    public async Task A_low_confidence_answer_reaches_the_queue_as_needs_human_with_its_summary_and_no_urgency()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build(FakeVariant.WithConfidence(0.4));

        var summary = await ScanAsync(services, workspace, "email");

        var (classifications, candidates, _) = await ReadAsync(services, workspace);
        Assert.All(classifications, c => Assert.Equal((TriageStatus.NeedsHuman, (double?)0.4), (c.Status, c.Confidence)));
        Assert.All(classifications, c => Assert.Matches("^(low_confidence|insufficient_info:.+)$", c.Reason!));
        Assert.Contains(classifications, c => c.Reason == "low_confidence");
        Assert.All(classifications, c => Assert.False(string.IsNullOrEmpty(c.Summary)));
        Assert.Equal(classifications.Count, candidates.Count);
        Assert.All(candidates, c => Assert.Equal((true, (string?)null, 1), (c.NeedsHuman, c.Urgency, c.SignalIds.Count)));
        Assert.Equal(summary.Sources[0].New, summary.Sources[0].NeedsHuman);
    }

    private ServiceProvider Build(IChatClient? client = null, Dictionary<string, string?>? settings = null)
    {
        var all = new Dictionary<string, string?>(settings ?? []) { ["Triage:CatalogPath"] = RepoPaths.Catalog };
        return TestServices.BuildWithSources(db.ConnectionString, services =>
        {
            if (client is not null)
            {
                var options = new ClassifierOptions { Model = FakeClassifierChatClient.ModelId };
                options.Prices[options.Model] = new SharedKernel.Ai.ModelPrice();
                services.AddSingleton(new SignalClassifier(client, new ClassifierPrompt([]), new ClassificationValidator([]), options));
            }
        }, all);
    }

    private static async Task<ScanRunSummary> ScanAsync(ServiceProvider services, Guid workspace, params string[] sources)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IScanService>().RunAsync(new ScanNowRequest(workspace, sources), Ct);
    }

    private static async Task<(List<SignalClassification> Classifications, List<Candidate> Candidates, int Relations)> ReadAsync(
        ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        return (
            await context.Classifications.Where(c => c.WorkspaceId == workspace).ToListAsync(Ct),
            await context.Candidates.Where(c => c.WorkspaceId == workspace).ToListAsync(Ct),
            await context.Relations.CountAsync(r => r.WorkspaceId == workspace, Ct));
    }

    private static async Task<List<ScanRunEvent>> EventsAsync(ServiceProvider services, Guid runId)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().RunEvents
            .Where(e => e.RunId == runId).OrderBy(e => e.Id).ToListAsync(Ct);
    }
}
