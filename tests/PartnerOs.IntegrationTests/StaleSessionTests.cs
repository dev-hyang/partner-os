using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Access;
using PartnerOs.Access.Persistence;
using PartnerOs.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>A browser that is still signed in when the demo is reset must be sent to sign-in: 401 and no cookie left.</summary>
[Trait("Category", "Integration")]
public sealed class StaleSessionTests(PostgresFixture db)
{
    private const string Password = "not-a-real-password";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_that_survives_a_reset_is_cleared_and_can_sign_in_again()
    {
        await using var host = new SignedInHost(await db.CreateSeparateAsync());
        using var browser = host.CreateClient();
        await SignInAsync(browser);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(browser, "candidates")).StatusCode);

        foreach (var database in host.Services.GetServices<IModuleDatabase>())
        {
            await database.ClearAsync(Ct);
        }

        using var refused = await GetAsync(browser, "candidates");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        var cleared = Assert.Single(refused.Headers.GetValues("Set-Cookie"), c => c.StartsWith("partneros.session=;", StringComparison.Ordinal));
        Assert.Contains("expires=Thu, 01 Jan 1970", cleared, StringComparison.Ordinal);
        Assert.Equal(0, await OutboxRowsAsync(host)); // No session, so nothing to audit as a denial.

        await SignInAsync(browser);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(browser, "candidates")).StatusCode);
    }

    [Fact]
    public async Task Signing_in_over_a_stale_cookie_works()
    {
        await using var host = new SignedInHost(await db.CreateSeparateAsync());
        using var browser = host.CreateClient();
        await SignInAsync(browser);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccessDbContext>().Members.ExecuteDeleteAsync(Ct);
        }

        await SignInAsync(browser); // The browser still sends the old cookie here.

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(browser, "me/capabilities")).StatusCode);
    }

    private static async Task SignInAsync(HttpClient browser)
    {
        using var token = await GetAsync(browser, "antiforgery");
        var json = await token.Content.ReadFromJsonAsync<JsonElement>(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/session", UriKind.Relative))
        {
            Content = JsonContent.Create(new { userId = "local", password = Password }),
        };
        request.Headers.Add("X-CSRF-TOKEN", json.GetProperty("token").GetString());
        using var response = await browser.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient browser, string path) =>
        browser.GetAsync(new Uri("/api/v1/" + path, UriKind.Relative), Ct);

    private static async Task<int> OutboxRowsAsync(SignedInHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccessDbContext>()
            .Set<PartnerOs.Persistence.Outbox.OutboxMessage>().CountAsync(Ct);
    }

    /// <summary>The real host over a throwaway database. Settings are host settings, so Program sees them from its first line.</summary>
    private sealed class SignedInHost(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            var target = new NpgsqlConnectionStringBuilder(connectionString);
            builder.UseSetting("PARTNEROS_ENV", "demo");
            builder.UseSetting("PARTNEROS_AI_SETTINGS", "none");
            builder.UseSetting("Database:Host", target.Host);
            builder.UseSetting("Database:Port", target.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Database:Database", target.Database);
            builder.UseSetting("Database:Username", target.Username);
            builder.UseSetting("Database:Password", target.Password);
            builder.UseSetting("Auth:LocalAccount:PasswordHash", AccessModule.HashPassword(Password));
            builder.UseSetting("Scheduling:Enabled", "false");
        }
    }
}
