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
public sealed partial class SignalTriageTests(PostgresFixture db)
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
        Assert.All(classifications, c => Assert.Equal(TriageStatus.Classified, c.Status));
        Assert.All(classifications, c => Assert.Equal(ClassifierPrompt.Version, c.PromptVersion));

        var grouped = candidates.SelectMany(c => c.SignalIds).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(classifications.Select(c => c.SignalId).Order(), grouped.Order());
        Assert.All(candidates, c => Assert.Equal(("question", "normal", false), (c.PrimaryType, c.Urgency, c.NeedsHuman)));

        var events = await EventsAsync(services, summary.RunId);
        Assert.Contains(events, e => e.Step == RunStep.Classify && e.Message.StartsWith("classify:", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Step == RunStep.Group && e.Message.Contains("opened=", StringComparison.Ordinal));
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
        await using var services = Build(new MeteredClient(100), budget);

        var summary = await ScanAsync(services, workspace, "email");

        var classifications = (await ReadAsync(services, workspace)).Classifications;
        Assert.Equal(3, classifications.Count(c => c.Status == TriageStatus.Classified));
        Assert.Equal(summary.Sources[0].New - 3, classifications.Count(c => c.Status == TriageStatus.Pending));
        Assert.Equal(300, summary.Tokens);
        var events = await EventsAsync(services, summary.RunId);
        Assert.Contains(events, e => e.Level == RunEventLevel.Warn && e.Message.StartsWith("Daily token budget reached", StringComparison.Ordinal));

        await using var larger = Build(new MeteredClient(100), new() { ["Triage:DailyTokenBudget"] = "0" });
        await using var scope = larger.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISignalTriage>().TriageAsync(workspace, [], Ct);

        Assert.Equal((summary.Sources[0].New - 3, 0, false), (result.Sent, result.Pending, result.BudgetReached));
    }

    [Fact]
    public async Task A_failing_model_call_keeps_the_signal_pending_then_sends_it_to_a_human_after_the_last_attempt()
    {
        var workspace = Guid.NewGuid();
        await using var services = Build(new FailingClient(), new() { ["Triage:MaxAttempts"] = "2" });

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
        await using var services = Build(new DuplicatingClient());

        var summary = await ScanAsync(services, workspace);

        var (classifications, candidates, relations) = await ReadAsync(services, workspace);
        var duplicates = classifications.Where(c => c.DuplicateOf is not null).ToList();
        Assert.NotEmpty(duplicates);
        Assert.All(duplicates, d => Assert.Contains(
            candidates, c => c.SignalIds.Contains(d.SignalId) && c.SignalIds.Contains(d.DuplicateOf!.Value)));
        var grouped = candidates.SelectMany(c => c.SignalIds).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(summary.Sources.Sum(s => s.New), grouped.Count);
        Assert.True(relations >= duplicates.Count);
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

    /// <summary>The fake classifier's answers, reporting a fixed token count per call.</summary>
    private sealed class MeteredClient(int tokens) : IChatClient
    {
        private readonly FakeClassifierChatClient inner = new();

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var response = await inner.GetResponseAsync(messages, options, cancellationToken);
            response.Usage = new UsageDetails { InputTokenCount = tokens - 10, OutputTokenCount = 10 };
            return response;
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() => inner.Dispose();
    }

    /// <summary>The fake classifier's answers, but it names the first candidate, of any kind, as the duplicate.</summary>
    private sealed partial class DuplicatingClient : IChatClient
    {
        private readonly FakeClassifierChatClient inner = new();

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var list = messages.ToList();
            var response = await inner.GetResponseAsync(list, options, cancellationToken);
            var first = FirstCandidate().Match(list.Last(m => m.Role == ChatRole.User).Text);
            if (!first.Success)
            {
                return response;
            }

            var answer = System.Text.Json.Nodes.JsonNode.Parse(response.Text)!.AsObject();
            answer["duplicate_of"] = System.Text.Json.JsonDocument.Parse($"\"{first.Groups[1].Value}\"").RootElement.GetString();
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer.ToJsonString()))
            {
                ModelId = response.ModelId,
                FinishReason = response.FinishReason,
                Usage = response.Usage,
            };
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() => inner.Dispose();

        [System.Text.RegularExpressions.GeneratedRegex("<candidates>\\s*\\[\\s*\\{\\s*\"id\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")]
        private static partial System.Text.RegularExpressions.Regex FirstCandidate();
    }

    private sealed class FailingClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("gateway unavailable");

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
