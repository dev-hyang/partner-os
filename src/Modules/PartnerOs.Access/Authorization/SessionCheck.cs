using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;

namespace PartnerOs.Access.Authorization;

/// <summary>
/// A valid cookie is not enough: its account must still be configured and still be a member. A demo reset or a removed
/// member leaves the cookie behind, so the session is dropped here and the call answers 401 like any other without one.
/// </summary>
internal static class SessionCheck
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var http = context.HttpContext;
        if (!http.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            return; // Static files and /health must keep working without the database.
        }

        if (context.Principal is { } user && CurrentUser.Id(user) is { } userId && await ExistsAsync(http, userId).ConfigureAwait(false))
        {
            return;
        }

        context.RejectPrincipal();
        await http.SignOutAsync(context.Scheme.Name).ConfigureAwait(false);
    }

    private static async Task<bool> ExistsAsync(HttpContext http, string userId)
    {
        var workspaceId = CurrentUser.Workspace(http);
        return http.RequestServices.GetRequiredService<LocalAccount>().Is(userId)
            && await http.RequestServices.GetRequiredService<AccessDbContext>().Members
                .AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, http.RequestAborted).ConfigureAwait(false);
    }
}
