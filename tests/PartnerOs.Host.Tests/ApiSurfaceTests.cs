using System.Net;
using PartnerOs.Host.Api;
using PartnerOs.Host.Environment;

namespace PartnerOs.Host.Tests;

/// <summary>ADR-0019 §2 and §7 without a database: sign-in is required, unsafe calls need antiforgery, strict headers.</summary>
public sealed class ApiSurfaceTests
{
    private static Dictionary<string, string?> Demo() => new()
    {
        [EnvironmentGuard.VariableName] = "demo",
        ["Intake:Sources:0:Name"] = "email",
        ["Intake:Sources:0:Kind"] = "fixture",
        ["Intake:Sources:0:Path"] = "email.json",
    };

    [Theory]
    [InlineData("/api/v1/candidates")]
    [InlineData("/api/v1/me/capabilities")]
    [InlineData("/api/v1/schedules")]
    [InlineData("/api/v1/schedules/next?cron=0%208%20*%20*%20*&timeZone=UTC")]
    [InlineData("/api/v1/runs")]
    [InlineData("/api/v1/runs/banner")]
    [InlineData("/api/v1/settings/general")]
    [InlineData("/api/v1/settings/schedules/versions")]
    [InlineData("/api/v1/settings/sources")]
    [InlineData("/api/v1/settings/sources/versions")]
    [InlineData("/api/v1/settings/members")]
    [InlineData("/api/v1/triage/setup")]
    public async Task Queue_and_capabilities_need_a_session(string path)
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("accept")]
    [InlineData("dismiss")]
    [InlineData("snooze")]
    [InlineData("reopen")]
    [InlineData("merge")]
    [InlineData("split")]
    [InlineData("correct")]
    public async Task Review_actions_need_a_session(string action)
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();
        using var body = new StringContent("""{"version":1}""", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(
            new Uri($"/api/v1/candidates/{Guid.NewGuid()}/{action}", UriKind.Relative), body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/v1/schedules")]
    [InlineData("PUT", "/api/v1/schedules/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/v1/schedules/pause-all")]
    [InlineData("POST", "/api/v1/schedules/resume-all")]
    [InlineData("PUT", "/api/v1/settings/general")]
    [InlineData("PUT", "/api/v1/settings/sources")]
    [InlineData("POST", "/api/v1/settings/sources/restore")]
    [InlineData("POST", "/api/v1/settings/schedules/restore")]
    [InlineData("POST", "/api/v1/runs")]
    [InlineData("POST", "/api/v1/runs/00000000-0000-0000-0000-000000000001/retry")]
    [InlineData("POST", "/api/v1/runs/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("POST", "/api/v1/runs/00000000-0000-0000-0000-000000000001/acknowledge")]
    public async Task Schedule_changes_and_run_controls_need_a_session(string method, string path)
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative))
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
        };

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/candidates/batch-accept/preview")]
    [InlineData("/api/v1/candidates/batch-accept")]
    public async Task Batch_accept_needs_a_session(string path)
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();
        using var body = new StringContent("""{"token":"x","items":[]}""", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri(path, UriKind.Relative), body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sign_in_without_the_antiforgery_header_is_refused()
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();
        using var body = new StringContent("""{"userId":"local","password":"x"}""", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/api/v1/session", UriKind.Relative), body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("antiforgery", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_response_carries_the_strict_headers()
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/v1/antiforgery", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task An_unknown_api_path_is_a_404_problem_not_the_web_app()
    {
        await using var factory = new HostFactory(Demo());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/v1/nothing-here", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
