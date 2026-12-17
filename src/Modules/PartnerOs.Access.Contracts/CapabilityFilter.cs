using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Contracts;

/// <summary>The signed-in user, from the session cookie (ADR-0019 §2).</summary>
public static class CurrentUser
{
    public static string? Id(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;
    }

    /// <summary>S1 has one workspace per instance (ADR-0011).</summary>
    public static Guid Workspace(HttpContext http) => Workspaces.Default;
}

/// <summary>Server-side capability check for an endpoint: 401 without a session, otherwise 403 with the reason and an audit row.</summary>
public static class CapabilityFilter
{
    public static TBuilder RequireCapability<TBuilder>(this TBuilder builder, string capability)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            if (CurrentUser.Id(http.User) is not { } userId)
            {
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in first.");
            }

            var authorizer = http.RequestServices.GetRequiredService<IAuthorizer>();
            var decision = await authorizer.CheckAsync(userId, CurrentUser.Workspace(http), capability, http.RequestAborted).ConfigureAwait(false);
            if (decision.Allowed)
            {
                return await next(context).ConfigureAwait(false);
            }

            var endpoint = $"{http.Request.Method} {(http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unknown"}";
            await authorizer.RecordDenialAsync(userId, CurrentUser.Workspace(http), decision, endpoint, http.RequestAborted).ConfigureAwait(false);
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: decision.Reason ?? "Not allowed.");
        });
}
