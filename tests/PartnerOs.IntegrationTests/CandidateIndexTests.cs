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

    [Fact]
    public async Task Signals_sharing_a_reference_are_found_however_far_apart_and_only_in_this_workspace()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();

        var ticket = Store(context, workspace, "ticket", "quarterly database access review", "m1", new() { ["threadId"] = "th-301" });
        Store(context, workspace, "mentions-it", "a note about BILL-301 rounding", "m1");
        Store(context, Guid.NewGuid(), "other-workspace", "same thread elsewhere", "m1", new() { ["threadId"] = "th-301" });
        Store(context, workspace, "unrelated", "webhook retry policy per merchant", "m1");
        await context.SaveChangesAsync(Ct);

        var index = new PgvectorCandidateIndex(context, workspace, "m1");
        var references = new ReferenceSet(["thread:email:th-301"], ["key:BILL-301"]);

        var linked = await index.ReferencingAsync(references, Ct);

        Assert.Equal(["email:mentions-it", "email:ticket"], linked.Select(c => c.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["thread:email:th-301"], linked.Single(c => c.SignalId == ticket).Refs.Own);
        Assert.Empty(await index.ReferencingAsync(ReferenceSet.None, Ct));
    }

    [Fact]
    public async Task Signals_sharing_an_identifier_token_are_found_case_insensitively_and_only_in_this_workspace()
    {
        // ADR-0008 §2: the lexical channel reads the GIN-indexed identifier_tokens column.
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();

        Store(context, workspace, "code", "converter rejects grams with err_parcel_weight_unit", "m1");
        Store(context, Guid.NewGuid(), "other-workspace", "labels fail: ERR_PARCEL_WEIGHT_UNIT", "m1");
        Store(context, workspace, "plain", "labels fail since the morning", "m1");
        await context.SaveChangesAsync(Ct);

        var index = new PgvectorCandidateIndex(context, workspace, "m1");
        var found = await index.ReferencingAsync(new ReferenceSet([], [], ["ERR_PARCEL_WEIGHT_UNIT"]), Ct);

        Assert.Equal("email:code", Assert.Single(found).Key);
        Assert.Equal(["err_parcel_weight_unit"], found[0].Refs.Ids);
    }

    private static Guid Store(
        IntakeDbContext context, Guid workspace, string id, string text, string model, Dictionary<string, string>? attributes = null)
    {
        var at = DateTimeOffset.UtcNow;
        var normalized = new NormalizedSignal(
            new SourceProvenance("email", id, "1", new Uri($"fixture://email/{id}"), at, SignalOrigins.Fixture),
            "a@example.com", at, id, text, attributes ?? new Dictionary<string, string>());
        var signal = Signal.From(normalized, workspace);
        context.Signals.Add(signal);
        context.SignalEmbeddings.Add(SignalEmbedding.Create(workspace, signal.Id, model, HashingEmbeddingGenerator.Embed(text), at));
        return signal.Id;
    }
}
