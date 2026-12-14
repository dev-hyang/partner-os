using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>The pgvector shortlist (ADR-0008 §1): nearest first, only this workspace and this model.</summary>
[Trait("Category", "Integration")]
public sealed class CandidateIndexTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_shortlist_is_nearest_first_and_never_crosses_workspace_or_model()
    {
        var workspace = Guid.NewGuid();
        var otherWorkspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();

        var near = Store(context, workspace, "near", "webhook retry policy per merchant", "m1");
        Store(context, workspace, "far", "quarterly database access review", "m1");
        Store(context, otherWorkspace, "other-workspace", "webhook retry policy per merchant", "m1");
        Store(context, workspace, "other-model", "webhook retry policy per merchant", "m2");
        await context.SaveChangesAsync(Ct);

        var index = new PgvectorCandidateIndex(context, workspace, "m1");
        var query = HashingEmbeddingGenerator.Embed("webhook retry policy per merchant please");
        index.Add(new IndexedVector(Guid.NewGuid(), "email:pending", query));

        var shortlist = await index.NearestAsync(query, count: 5, Ct);

        Assert.Equal(["email:near", "email:far", "email:pending"], shortlist.Select(c => c.Key));
        Assert.Equal(near, shortlist[0].SignalId);
    }

    private static Guid Store(IntakeDbContext context, Guid workspace, string id, string text, string model)
    {
        var at = DateTimeOffset.UtcNow;
        var normalized = new NormalizedSignal(
            new SourceProvenance("email", id, "1", new Uri($"fixture://email/{id}"), at, SignalOrigins.Fixture),
            "a@example.com", at, id, text, new Dictionary<string, string>());
        var signal = Signal.From(normalized, workspace);
        context.Signals.Add(signal);
        context.SignalEmbeddings.Add(SignalEmbedding.Create(workspace, signal.Id, model, HashingEmbeddingGenerator.Embed(text), at));
        return signal.Id;
    }
}
