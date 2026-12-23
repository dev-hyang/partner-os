using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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

        var actual = await PutAsync(services, user, tab, $$$"""{"baseVersion":{{{version}}},"document":{"sources":[{"id":"chat","enabled":true}]}}""");

        Assert.Equal(status, actual);
        var payloads = await access.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == Workspaces.Default).Select(m => m.Payload).ToListAsync(Ct);
        var audit = Assert.Single(payloads, p => p.Contains(user, StringComparison.Ordinal));
        Assert.Equal(reason is not null, audit.Contains("access.denied", StringComparison.Ordinal));
        Assert.Contains(reason ?? "settings:sources", audit, StringComparison.Ordinal);
    }

    private static async Task<int> PutAsync(ServiceProvider services, string user, string tab, string json)
    {
        var routes = new Routes(services);
        SettingsEndpoints.Map(routes);
        var endpoint = routes.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Single(e =>
            e.RoutePattern.RawText == $"/settings/{tab}" && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("PUT"));
        await using var scope = services.CreateAsyncScope();
        var http = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user)], "test")),
        };
        http.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>(new HasBody());
        http.Request.Method = "PUT";
        http.Request.ContentType = "application/json";
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        http.SetEndpoint(endpoint);

        await endpoint.RequestDelegate!(http);

        return http.Response.StatusCode;
    }

    private sealed class HasBody : Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    /// <summary>Collects the mapped endpoints; no server is started.</summary>
    private sealed class Routes(IServiceProvider services) : IEndpointRouteBuilder
    {
        public IServiceProvider ServiceProvider => services;

        public ICollection<EndpointDataSource> DataSources { get; } = [];

        public IApplicationBuilder CreateApplicationBuilder() => new ApplicationBuilder(services);
    }
}
