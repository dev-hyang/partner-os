using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// The transactional outbox (ADR-0013): events saved with the state change, dispatched in process,
/// failures recorded for retry. Each test uses a different module's outbox so parallel tests never claim each other's rows.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OutboxTests(PostgresFixture db)
{
    [Fact]
    public async Task A_saved_event_is_delivered_once_and_marked_processed()
    {
        var consumer = new RecordingConsumer();
        await using var services = TestServices.Build(db.ConnectionString, s => s
            .AddIntegrationEvent<TestEvent>("test.happened")
            .AddSingleton<IIntegrationEventConsumer<TestEvent>>(consumer));
        var evt = new TestEvent(Guid.NewGuid(), Workspaces.Default, DateTimeOffset.UtcNow, "hello");
        await SaveEventAsync<TriageDbContext>(services, evt);

        var store = services.GetServices<IOutboxStore>().Single(s => s.ModuleName == "triage");
        await store.DispatchBatchAsync(TestContext.Current.CancellationToken);
        await store.DispatchBatchAsync(TestContext.Current.CancellationToken);

        var processed = await Db.ScalarAsync(db.ConnectionString, "SELECT processed_at IS NOT NULL FROM triage.outbox_messages WHERE id = @id", ("id", evt.EventId));
        Assert.Equal([evt.EventId], consumer.Received.Select(e => e.EventId));
        Assert.Equal(true, processed);
    }

    [Fact]
    public async Task A_failing_consumer_leaves_the_event_pending_with_the_error_type()
    {
        await using var services = TestServices.Build(db.ConnectionString, s => s
            .AddIntegrationEvent<TestEvent>("test.happened")
            .AddSingleton<IIntegrationEventConsumer<TestEvent>, FailingConsumer>());
        var evt = new TestEvent(Guid.NewGuid(), Workspaces.Default, DateTimeOffset.UtcNow, "boom");
        await SaveEventAsync<AccessDbContext>(services, evt);

        await services.GetServices<IOutboxStore>().Single(s => s.ModuleName == "access").DispatchBatchAsync(TestContext.Current.CancellationToken);

        var row = await Db.ScalarAsync(db.ConnectionString,
            "SELECT attempts || ':' || last_error || ':' || (processed_at IS NULL) FROM access.outbox_messages WHERE id = @id", ("id", evt.EventId));
        Assert.Equal("1:InvalidOperationException:true", row);
    }

    private static async Task SaveEventAsync<TContext>(IServiceProvider services, TestEvent evt)
        where TContext : Microsoft.EntityFrameworkCore.DbContext
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        context.AddIntegrationEvent(scope.ServiceProvider.GetRequiredService<IntegrationEventRegistry>(), evt);
        await context.SaveChangesAsync();
    }

    public sealed record TestEvent(Guid EventId, Guid WorkspaceId, DateTimeOffset OccurredAt, string Note) : IIntegrationEvent;

    private sealed class RecordingConsumer : IIntegrationEventConsumer<TestEvent>
    {
        public List<TestEvent> Received { get; } = [];

        public Task HandleAsync(TestEvent integrationEvent, CancellationToken cancellationToken)
        {
            Received.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingConsumer : IIntegrationEventConsumer<TestEvent>
    {
        public Task HandleAsync(TestEvent integrationEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("consumer failed");
    }
}
