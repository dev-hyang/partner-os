using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Authorization;

/// <summary>Sign-in, sign-out and "what may I do" (ADR-0019 §2). The UI's disabled controls come from capabilities.</summary>
internal static class AccessEndpoints
{
    internal sealed record SignIn(string? UserId, string? Password);

    internal sealed record Me(string UserId, IReadOnlyList<AccessDecision> Capabilities);

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/antiforgery", (HttpContext http, IAntiforgery antiforgery) =>
            Results.Ok(new { token = antiforgery.GetAndStoreTokens(http).RequestToken })).AllowAnonymous();

        api.MapPost("/session", SignInAsync).AllowAnonymous().RequireRateLimiting(AccessModule.SignInRateLimit);

        api.MapDelete("/session", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
            return Results.NoContent();
        });

        api.MapGet("/me/capabilities", async (HttpContext http, IAuthorizer authorizer) =>
        {
            var userId = CurrentUser.Id(http.User)!;
            var capabilities = await authorizer.CapabilitiesAsync(userId, CurrentUser.Workspace(http), http.RequestAborted).ConfigureAwait(false);
            return Results.Ok(new Me(userId, capabilities));
        });
    }

    private static async Task<IResult> SignInAsync(SignIn body, HttpContext http, LocalAccount account, AccessDbContext db, IClock clock)
    {
        if (!account.Configured)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "No local account is configured.");
        }

        if (body.UserId is null || body.Password is null || !account.Verify(body.UserId, body.Password))
        {
            // One message for a wrong user and a wrong password: no account enumeration.
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Wrong user or password.");
        }

        await account.EnsureOwnerAsync(db, CurrentUser.Workspace(http), clock.UtcNow, http.RequestAborted).ConfigureAwait(false);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, account.UserId)], CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity)).ConfigureAwait(false);
        return Results.NoContent();
    }
}
