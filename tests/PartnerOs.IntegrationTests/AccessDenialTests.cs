using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Domain;
using PartnerOs.Audit.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.IntegrationTests;

/// <summary>A refused call leaves an audit row with decision deny (ADR-0019 §2), through the Access outbox.</summary>
[Trait("Category", "Integration")]
public sealed class AccessDenialTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_denial_is_audited_with_the_route_pattern_and_the_reason()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        var decision = new AccessDecision(Capabilities.ActOnItems, false, "Requires Member");

        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAuthorizer>()
                .RecordDenialAsync("viewer-1", workspace, decision, "POST /api/v1/candidates/{id:guid}/accept", Ct);
        }

        await DeliverAsync(services, workspace);
        await using var read = services.CreateAsyncScope();
        var row = await read.ServiceProvider.GetRequiredService<AuditDbContext>().Events.AsNoTracking()
            .SingleAsync(e => e.WorkspaceId == workspace, Ct);
        Assert.Equal(
            ("user:viewer-1", "access.denied", "POST /api/v1/candidates/{id:guid}/accept", AuditDecision.Deny),
            (row.Actor, row.Action, row.Target, row.Decision));
        using var after = JsonDocument.Parse(row.After!);
        Assert.Equal("Requires Member", after.RootElement.GetProperty("reason").GetString());
    }

    /// <summary>Only this workspace's rows: the dispatcher would claim other tests' rows (shared database).</summary>
    private static async Task DeliverAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IntegrationEventPublisher>();
        foreach (var message in await access.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace && m.ProcessedAt == null).ToListAsync(Ct))
        {
            await publisher.PublishAsync(message.Type, message.Payload, Ct);
        }
    }
}
