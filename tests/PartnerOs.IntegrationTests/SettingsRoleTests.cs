using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Access.Settings;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>Who may save a Settings tab (PRD S1 §5.6, CR-010), through the mapped endpoints and their capability filter.</summary>
[Trait("Category", "Integration")]
public sealed class SettingsRoleTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(nameof(Role.Maintainer), "sources", StatusCodes.Status204NoContent, null)]
    [InlineData(nameof(Role.Member), "sources", StatusCodes.Status403Forbidden, "Requires Maintainer")]
    [InlineData(nameof(Role.Viewer), "sources", StatusCodes.Status403Forbidden, "Requires Maintainer")]
    [InlineData(nameof(Role.Maintainer), "general", StatusCodes.Status403Forbidden, "Requires Owner")]
    public async Task Saving_a_tab_needs_its_minimum_role_and_a_refusal_is_audited(string role, string tab, int status, string? reason)
    {
        var user = $"{role}-{Guid.NewGuid():N}";
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        access.Members.Add(Member.Join(Workspaces.Default, user, Enum.Parse<Role>(role), null, DateTimeOffset.UtcNow));
        await access.SaveChangesAsync(Ct);
        var version = (await scope.ServiceProvider.GetRequiredService<SourcesReader>().SourcesAsync(Workspaces.Default, Ct)).Version;

        var (actual, _) = await EndpointCaller.SendAsync(services, SettingsEndpoints.Map, "PUT", $"/settings/{tab}", user, $$$"""{"baseVersion":{{{version}}},"document":{"sources":[{"id":"chat","enabled":true}]}}""");

        Assert.Equal(status, actual);
        var payloads = await access.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == Workspaces.Default).Select(m => m.Payload).ToListAsync(Ct);
        var audit = Assert.Single(payloads, p => p.Contains(user, StringComparison.Ordinal));
        Assert.Equal(reason is not null, audit.Contains("access.denied", StringComparison.Ordinal));
        Assert.Contains(reason ?? "settings:sources", audit, StringComparison.Ordinal);
    }
}
