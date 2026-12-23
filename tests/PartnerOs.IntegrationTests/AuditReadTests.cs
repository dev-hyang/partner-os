using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Api;
using PartnerOs.Audit.Contracts;
using PartnerOs.Audit.Domain;
using PartnerOs.Audit.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

/// <summary>Who sees which audit rows (PRD S1 §5.6, CR-011), through the mapped endpoint, and paging.</summary>
[Trait("Category", "Integration")]
public sealed class AuditReadTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(nameof(Role.Viewer), "own")]
    [InlineData(nameof(Role.Member), "own")]
    [InlineData(nameof(Role.Maintainer), "all")]
    [InlineData(nameof(Role.Owner), "all")]
    public async Task Below_maintainer_only_own_actions_show_and_never_system_or_refused_rows(string role, string scope)
    {
        var tag = Guid.NewGuid().ToString("N");
        var user = $"{role}-{tag}";
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        await JoinAsync(services, user, Enum.Parse<Role>(role));
        await SeedAsync(
            services,
            Row($"user:{user}", "candidate.accept", $"own:{tag}"),
            Row($"user:other-{tag}", "candidate.accept", $"other:{tag}"),
            Row("system", "runs.purge", $"system:{tag}"),
            Row($"user:{user}", AuditRequested.AccessDenied, $"denied:{tag}", AuditDecision.Deny));

        var (status, body) = await EndpointCaller.SendAsync(services, AuditEndpoints.Map, "GET", "/audit", user);

        Assert.Equal(StatusCodes.Status200OK, status);
        using var page = JsonDocument.Parse(body);
        var seen = page.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("target").GetString()!)
            .Where(t => t.EndsWith(tag, StringComparison.Ordinal)).Select(t => t.Split(':')[0]).Order(StringComparer.Ordinal);
        Assert.Equal(scope, page.RootElement.GetProperty("scope").GetString());
        Assert.Equal(scope == "own" ? ["own"] : ["denied", "other", "own", "system"], seen);
    }

    [Fact]
    public async Task Somebody_outside_the_workspace_sees_nothing()
    {
        await using var services = TestServices.BuildWithSources(db.ConnectionString);

        var (status, _) = await EndpointCaller.SendAsync(services, AuditEndpoints.Map, "GET", "/audit", $"stranger-{Guid.NewGuid():N}");

        Assert.Equal(StatusCodes.Status403Forbidden, status);
    }

    [Fact]
    public async Task Pages_run_newest_first_without_gaps_and_values_come_back_as_stored()
    {
        var workspace = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        var oldest = Row("user:a", "settings.save", "settings:sources", at: at.AddMinutes(-1), workspace: workspace, after: """{"name":"[PERSON_1]"}""");
        await SeedAsync(services, [oldest, .. Enumerable.Range(0, AuditReader.PageSize).Select(i => Row("system", "x.y", $"t:{i}", at: at, workspace: workspace))]);
        await using var scope = services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<AuditReader>();

        var first = await reader.ListAsync(workspace, null, null, Ct);
        Assert.True(TimeCursor.TryDecode(first.Next, out var cursor));
        var second = await reader.ListAsync(workspace, null, cursor, Ct);

        Assert.Equal(AuditReader.PageSize, first.Items.Select(i => i.Id).Distinct().Count());
        var last = Assert.Single(second.Items);
        Assert.Equal((oldest.Id, "[PERSON_1]"), (last.Id, last.After!.Value.GetProperty("name").GetString()));
        Assert.Null(second.Next);
    }

    /// <summary>In the future by default, so rows other tests write to the shared workspace cannot push these off page one.</summary>
    private static AuditEvent Row(
        string actor, string action, string target, AuditDecision decision = AuditDecision.Allow, DateTimeOffset? at = null,
        Guid? workspace = null, string? after = null) =>
        AuditEvent.Record(workspace ?? Workspaces.Default, actor, action, target, 1, decision, at ?? DateTimeOffset.UtcNow.AddYears(1), after: after);

    private static async Task JoinAsync(ServiceProvider services, string user, Role role)
    {
        await using var scope = services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        access.Members.Add(Member.Join(Workspaces.Default, user, role, null, DateTimeOffset.UtcNow));
        await access.SaveChangesAsync(Ct);
    }

    private static async Task SeedAsync(ServiceProvider services, params AuditEvent[] rows)
    {
        await using var scope = services.CreateAsyncScope();
        var audit = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        audit.Events.AddRange(rows);
        await audit.SaveChangesAsync(Ct);
    }
}
