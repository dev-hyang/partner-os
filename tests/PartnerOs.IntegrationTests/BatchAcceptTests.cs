using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// Previewed batch accept on a real database (ADR-0019 §6, condition 4): the preview signs what it shows, the accept
/// takes nothing outside the token, re-checks every rule and skips a Candidate that changed in between.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BatchAcceptTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_then_accept_takes_the_qualifying_candidates_and_skips_one_that_changed()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var first = await SeedAsync(services, workspace, 0.95);
        var second = await SeedAsync(services, workspace, 0.97);
        var unsure = await SeedAsync(services, workspace, 0.6);
        var injected = await SeedAsync(services, workspace, 0.99, injection: "high");

        var preview = await RunAsync(services, b => b.PreviewAsync(Context(workspace), Ct));
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CandidateActions>().SnoozeAsync(Context(workspace), second.Id, second.Version, Start.AddDays(1), Ct);
        }

        var items = preview.Items.Select(i => new BatchItem(i.Id, i.Version)).ToList();
        var result = await RunAsync(services, b => b.AcceptAsync(Context(workspace), new BatchAcceptRequest(preview.Token, items), Ct));

        Assert.Equal([first.Id, second.Id], preview.Items.Select(i => i.Id).Order());
        Assert.Equal(1, preview.Excluded["confidence below its model's batch threshold"]);
        Assert.Equal(1, preview.Excluded["injection suspected"]);
        Assert.Equal(first.Id, Assert.Single(result!.Accepted).Id);
        Assert.Equal((second.Id, "changed since the preview"), (Assert.Single(result.Skipped).Id, result.Skipped[0].Reason));
        Assert.Equal((CandidateState.Accepted, CandidateState.Open, CandidateState.Open),
            (await StateAsync(services, first.Id), await StateAsync(services, unsure.Id), await StateAsync(services, injected.Id)));
    }

    [Fact]
    public async Task Accept_without_a_valid_token_or_with_an_item_outside_it_does_nothing()
    {
        var workspace = Guid.NewGuid();
        await using var services = Services();
        var shown = await SeedAsync(services, workspace, 0.95);
        var preview = await RunAsync(services, b => b.PreviewAsync(Context(workspace), Ct));
        var outside = await SeedAsync(services, workspace, 0.95);
        BatchItem[] both = [new(shown.Id, shown.Version), new(outside.Id, outside.Version)];

        var noToken = await RunAsync(services, b => b.AcceptAsync(Context(workspace), new BatchAcceptRequest(null, both[..1]), Ct));
        var forged = await RunAsync(services, b => b.AcceptAsync(Context(workspace), new BatchAcceptRequest(preview.Token + "x", both[..1]), Ct));
        var widened = await RunAsync(services, b => b.AcceptAsync(Context(workspace), new BatchAcceptRequest(preview.Token, both), Ct));
        var otherUser = await RunAsync(services, b => b.AcceptAsync(new ActionContext(workspace, "someone", null), new BatchAcceptRequest(preview.Token, both[..1]), Ct));

        Assert.Equal((null, null, null, null), (noToken, forged, widened, otherUser));
        Assert.Equal((CandidateState.Open, CandidateState.Open), (await StateAsync(services, shown.Id), await StateAsync(services, outside.Id)));
    }

    private ServiceProvider Services() => TestServices.Build(db.ConnectionString, s =>
    {
        s.AddSingleton<IClock>(new MutableClock(Start));
        s.AddSingleton(new BatchThresholds(new Dictionary<string, double>(StringComparer.Ordinal) { ["test-model"] = 0.9 }));
    });

    private static ActionContext Context(Guid workspace) => new(workspace, "local", null);

    private static async Task<T> RunAsync<T>(ServiceProvider services, Func<BatchAccept, Task<T>> run)
    {
        await using var scope = services.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<BatchAccept>());
    }

    private static async Task<CandidateState> StateAsync(ServiceProvider services, Guid id)
    {
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<TriageDbContext>().Candidates.AsNoTracking().SingleAsync(c => c.Id == id, Ct)).State;
    }

    private static async Task<Candidate> SeedAsync(ServiceProvider services, Guid workspace, double confidence, string injection = "none")
    {
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var row = SignalClassification.Queue(workspace, Guid.NewGuid(), Start);
        row.Describe("email:b" + Guid.NewGuid().ToString("N")[..6], "email", DateTimeOffset.UtcNow);
        row.Classify(new ClassifiedFields(true, "bug", "normal", "billing-service", "s", injection, null, confidence), new CallTotals("test-model", "v", 1, 1, 0), Start);
        var candidate = Candidate.Open(workspace, [row.SignalId], Start);
        candidate.Absorb("bug", "normal", Start);
        triage.AddRange(row, candidate);
        await triage.SaveChangesAsync(Ct);
        return candidate;
    }
}
