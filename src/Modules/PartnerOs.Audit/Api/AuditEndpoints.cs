using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Audit.Api;

/// <summary><c>GET /api/v1/audit</c>: every member reads their own rows, a Maintainer or the Owner reads all (CR-011).</summary>
internal static class AuditEndpoints
{
    public static void Map(IEndpointRouteBuilder api) => api.MapGet("/audit", ListAsync).RequireCapability(Capabilities.ViewQueue);

    private static async Task<IResult> ListAsync(HttpContext http, AuditReader reader, IAuthorizer authorizer, string? cursor)
    {
        if (!TimeCursor.TryDecode(cursor, out var before))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The cursor is not valid; start from the first page.");
        }

        var user = CurrentUser.Id(http.User) ?? throw new InvalidOperationException("No signed-in user.");
        var workspace = CurrentUser.Workspace(http);
        var all = await authorizer.CheckAsync(user, workspace, Capabilities.ViewAllAudit, http.RequestAborted).ConfigureAwait(false);
        return Results.Ok(await reader.ListAsync(workspace, all.Allowed ? null : user, before, http.RequestAborted).ConfigureAwait(false));
    }
}
