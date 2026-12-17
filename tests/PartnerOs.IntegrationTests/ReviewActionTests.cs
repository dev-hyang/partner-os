using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Audit.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Api;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// The review actions on a real database (ADR-0019 §3–4, US-5): optimistic concurrency on <c>xmin</c>, the audit row
/// through the outbox row with before and after, merge moving relations, and a snooze running out when read.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReviewActionTests(PostgresFixture db)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accept_changes_the_state_and_the_audit_row_follows_through_the_outbox()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString, s => s.AddSingleton<IClock>(new MutableClock(Start)));
        var candidate = await SeedAsync(services, workspace, "high");

        var outcome = await ActAsync(services, a => a.AcceptAsync(Context(workspace), candidate.Id, candidate.Version, Ct));
        await DeliverAsync(services, workspace);
        await DeliverAsync(services, workspace); // at-least-once: a second delivery adds nothing

        Assert.Equal(ActionStatus.Done, outcome.Status);
        Assert.Equal("accepted", outcome.Response!.State);
        Assert.NotEqual(candidate.Version, outcome.Response.Version);
        var audit = Assert.Single(await AuditAsync(services, workspace));
        Assert.Equal(("user:local", "candidate.accept", $"candidate:{candidate.Id}"), (audit.Actor, audit.Action, audit.Target));
        Assert.Equal("open", Field(audit.Before, "state"));
        Assert.Equal("accepted", Field(audit.After, "state"));
        Assert.Null(Field(audit.After, "urgency"));
    }

    [Fact]
    public async Task A_stale_version_is_refused_and_changes_nothing()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString, s => s.AddSingleton<IClock>(new MutableClock(Start)));
        var candidate = await SeedAsync(services, workspace, "normal");
        var snoozed = await ActAsync(services, a => a.SnoozeAsync(Context(workspace), candidate.Id, candidate.Version, Start.AddDays(1), Ct));

        var stale = await ActAsync(services, a => a.AcceptAsync(Context(workspace), candidate.Id, candidate.Version, Ct));
        var refused = await ActAsync(services, a => a.ReopenAsync(Context(workspace), Guid.NewGuid(), 1, Ct));

        Assert.Equal((ActionStatus.Done, ActionStatus.Stale, ActionStatus.NotFound), (snoozed.Status, stale.Status, refused.Status));
        Assert.Equal(CandidateState.Snoozed, (await LoadAsync(services, candidate.Id)).State);
    }

    [Fact]
    public async Task Merge_moves_signals_and_relations_and_drops_links_to_the_target_itself()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString, s => s.AddSingleton<IClock>(new MutableClock(Start)));
        var source = await SeedAsync(services, workspace, "high");
        var target = await SeedAsync(services, workspace, "low");
        var shared = Relation.SignalRef(Guid.NewGuid());
        await RelateAsync(services, workspace, source.Id, Relation.SignalRef(target.SignalIds[0]), shared, Relation.ServiceRef("billing-service"));
        await RelateAsync(services, workspace, target.Id, shared);

        var outcome = await ActAsync(services, a => a.MergeAsync(
            Context(workspace), source.Id, new MergeRequest(source.Version, target.Id, target.Version), Ct));
        await DeliverAsync(services, workspace);

        Assert.Equal(("merged", ActionStatus.Done), (outcome.Response!.State, outcome.Status));
        var kept = await LoadAsync(services, target.Id);
        Assert.Equal(("high", 2), (kept.Urgency, kept.SignalIds.Count));
        var refs = await RefsAsync(services, target.Id);
        Assert.Equal([Relation.ServiceRef("billing-service"), shared], refs.Order(StringComparer.Ordinal));
        Assert.Empty(await RefsAsync(services, source.Id));
        Assert.Equal(2, (await AuditAsync(services, workspace)).Count(e => e.Action == "candidate.merge"));
    }

    [Fact]
    public async Task Split_saves_a_new_open_candidate()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString, s => s.AddSingleton<IClock>(new MutableClock(Start)));
        var candidate = await SeedAsync(services, workspace, "normal", signals: 2);

        var outcome = await ActAsync(services, a => a.SplitAsync(Context(workspace), candidate.Id, candidate.Version, [candidate.SignalIds[1]], Ct));

        var created = await LoadAsync(services, outcome.Response!.Created!.Value);
        Assert.Equal((CandidateState.Open, candidate.SignalIds[1]), (created.State, Assert.Single(created.SignalIds)));
        Assert.Single((await LoadAsync(services, candidate.Id)).SignalIds);
    }

    [Fact]
    public async Task A_snoozed_candidate_is_listed_as_open_once_its_date_has_passed()
    {
        var workspace = Guid.NewGuid();
        var clock = new MutableClock(Start);
        await using var services = TestServices.Build(db.ConnectionString, s => s.AddSingleton<IClock>(clock));
        var candidate = await SeedAsync(services, workspace, "normal");
        await ActAsync(services, a => a.SnoozeAsync(Context(workspace), candidate.Id, candidate.Version, Start.AddHours(4), Ct));

        var before = await ListAsync(services, workspace, CandidateState.Open);
        clock.UtcNow = Start.AddHours(5);
        var after = await ListAsync(services, workspace, CandidateState.Open);

        Assert.Empty(before);
        Assert.Equal("open", Assert.Single(after).State);
        Assert.Empty(await ListAsync(services, workspace, CandidateState.Snoozed));
    }

    private static ActionContext Context(Guid workspace) => new(workspace, "local", null);

    private static async Task<ActionOutcome> ActAsync(ServiceProvider services, Func<CandidateActions, Task<ActionOutcome>> act)
    {
        await using var scope = services.CreateAsyncScope();
        return await act(scope.ServiceProvider.GetRequiredService<CandidateActions>());
    }

    private static async Task<Candidate> SeedAsync(ServiceProvider services, Guid workspace, string urgency, int signals = 1)
    {
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var candidate = Candidate.Open(workspace, Enumerable.Range(0, signals).Select(_ => Guid.NewGuid()), Start);
        candidate.Absorb("bug", urgency, Start);
        triage.Candidates.Add(candidate);
        await triage.SaveChangesAsync(Ct);
        return candidate;
    }

    private static async Task RelateAsync(ServiceProvider services, Guid workspace, Guid candidate, params string[] refs)
    {
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        triage.Relations.AddRange(refs.Select(r => Relation.Create(workspace, candidate, r, RelationKind.Related, 0.7, "seeded", Start)));
        await triage.SaveChangesAsync(Ct);
    }

    private static async Task<Candidate> LoadAsync(ServiceProvider services, Guid id)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TriageDbContext>().Candidates.AsNoTracking().SingleAsync(c => c.Id == id, Ct);
    }

    private static async Task<List<string>> RefsAsync(ServiceProvider services, Guid id)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TriageDbContext>().Relations
            .Where(r => r.CandidateId == id).Select(r => r.RelatedRef).ToListAsync(Ct);
    }

    private static async Task<IReadOnlyList<QueueItem>> ListAsync(ServiceProvider services, Guid workspace, CandidateState state)
    {
        await using var scope = services.CreateAsyncScope();
        var filter = new QueueFilter(null, null, null, null, null, null, null);
        return (await scope.ServiceProvider.GetRequiredService<QueueReader>().ListAsync(workspace, filter, null, state, Ct)).Items;
    }

    /// <summary>
    /// Delivers this workspace's pending triage outbox rows through the real publisher and Audit consumer. Test classes
    /// share the database, so the test never runs the dispatcher: that would claim other tests' rows (SKIP LOCKED).
    /// </summary>
    private static async Task DeliverAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        var triage = scope.ServiceProvider.GetRequiredService<TriageDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IntegrationEventPublisher>();
        var pending = await triage.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace && m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct);
        foreach (var message in pending)
        {
            await publisher.PublishAsync(message.Type, message.Payload, Ct);
        }
    }

    private static async Task<List<Audit.Domain.AuditEvent>> AuditAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().Events.AsNoTracking()
            .Where(e => e.WorkspaceId == workspace).OrderBy(e => e.At).ToListAsync(Ct);
    }

    private static string? Field(string? json, string name) =>
        json is not null && JsonDocument.Parse(json).RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
}
