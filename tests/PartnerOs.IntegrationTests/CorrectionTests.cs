using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// Corrections as evaluation feedback (ADR-0019 §5): a correction updates the Candidate and keeps the model's and the
/// person's value; merge and split record the person's verdict on duplicate links; the export reads keys and codes.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CorrectionTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Correcting_urgency_updates_the_candidate_and_keeps_both_values()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var candidate = await SeedAsync(services, workspace, ("email:x1", null));
        var signal = candidate.SignalIds[0];

        var done = await ActAsync(services, a => a.CorrectAsync(Context(workspace), candidate.Id, new CorrectRequest(candidate.Version, signal, "urgency", "critical"), Ct));
        var stale = await ActAsync(services, a => a.CorrectAsync(Context(workspace), candidate.Id, new CorrectRequest(candidate.Version, signal, "type", "bug"), Ct));
        var stranger = await ActAsync(services, a => a.CorrectAsync(
            Context(workspace), candidate.Id, new CorrectRequest(done.Response!.Version, Guid.NewGuid(), "type", "bug"), Ct));

        Assert.Equal((ActionStatus.Done, ActionStatus.Stale, ActionStatus.Refused), (done.Status, stale.Status, stranger.Status));
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var saved = await triage.Candidates.AsNoTracking().SingleAsync(c => c.Id == candidate.Id, Ct);
        Assert.Equal(("critical", 4), (saved.Urgency, saved.UrgencyRank));
        var row = await triage.Corrections.AsNoTracking().SingleAsync(c => c.WorkspaceId == workspace, Ct);
        Assert.Equal(("email:x1", "urgency", "normal", "critical", "local", "test-model", "s1-classify-v5"),
            (row.SignalKey, row.Field, row.ModelValue, row.CorrectedValue, row.CorrectedBy, row.Model, row.PromptVersion));
        var detail = await scope.ServiceProvider.GetRequiredService<QueueReader>().FindAsync(workspace, candidate.Id, Ct);
        Assert.Equal(("urgency", "critical"), (Assert.Single(detail!.Corrections).Field, detail.Corrections[0].CorrectedValue));
    }

    [Fact]
    public async Task Merge_and_split_record_duplicate_verdicts_and_the_export_reads_them_oldest_first()
    {
        var workspace = Guid.NewGuid();
        var clock = new MutableClock(Start);
        await using var services = Services(clock);
        var target = await SeedAsync(services, workspace, ("tracker:t1", null));
        var source = await SeedAsync(services, workspace, ("chat:c1", null));
        var pair = await SeedAsync(services, workspace, ("mr:m1", null), ("email:e1", "mr:m1"));

        await ActAsync(services, a => a.MergeAsync(Context(workspace), source.Id, new MergeRequest(source.Version, target.Id, target.Version), Ct));
        clock.UtcNow = Start.AddMinutes(1);
        await ActAsync(services, a => a.SplitAsync(Context(workspace), pair.Id, pair.Version, [pair.SignalIds[1]], Ct));

        await using var scope = services.CreateAsyncScope();
        var examples = await scope.ServiceProvider.GetRequiredService<ICorrectionSource>().ReadAsync(workspace, Ct);
        Assert.Equal(
            [("chat:c1", "duplicate", "none", "tracker:t1"), ("email:e1", "duplicate", "mr:m1", "none")],
            examples.Select(e => (e.SignalKey, e.Field, e.ModelValue, e.CorrectedValue)));
    }

    private ServiceProvider Services(IClock? clock = null) =>
        TestServices.Build(db.ConnectionString, s => s.AddSingleton(clock ?? new MutableClock(Start)));

    private static ActionContext Context(Guid workspace) => new(workspace, "local", null);

    private static async Task<ActionOutcome> ActAsync(ServiceProvider services, Func<CandidateActions, Task<ActionOutcome>> act)
    {
        await using var scope = services.CreateAsyncScope();
        return await act(scope.ServiceProvider.GetRequiredService<CandidateActions>());
    }

    /// <summary>A Candidate whose signals are classified "bug / normal / billing-service"; a signal may name the key it duplicates.</summary>
    private static async Task<Candidate> SeedAsync(ServiceProvider services, Guid workspace, params (string Key, string? DuplicateOf)[] signals)
    {
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var ids = signals.ToDictionary(s => s.Key, _ => Guid.NewGuid());
        foreach (var (key, duplicateOf) in signals)
        {
            var row = SignalClassification.Queue(workspace, ids[key], Start);
            row.Describe(key, key.Split(':')[0], DateTimeOffset.UtcNow);
            var fields = new ClassifiedFields(true, "bug", "normal", "billing-service", "summary", "none", duplicateOf is null ? null : ids[duplicateOf], 0.8);
            row.Classify(fields, new CallTotals("test-model", "s1-classify-v5", 10, 5, 0), Start);
            triage.Classifications.Add(row);
        }

        var candidate = Candidate.Open(workspace, ids.Values, Start);
        candidate.Absorb("bug", "normal", Start);
        triage.Candidates.Add(candidate);
        await triage.SaveChangesAsync(Ct);
        return candidate;
    }
}
