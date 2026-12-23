using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;

namespace PartnerOs.Access.Settings;

/// <summary>
/// <c>/api/v1/settings</c> (PRD S1 §5.6). Everyone reads a tab; its minimum role saves it; the history needs a
/// Maintainer, like the Audit tab; only an Owner restores (ADR-0010 §3).
/// </summary>
internal static class SettingsEndpoints
{
    internal sealed record Save(int? BaseVersion, JsonElement? Document);

    internal sealed record Restore(int? Version, int? BaseVersion);

    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings");
        settings.MapGet("/general", async (HttpContext http, SettingsReader reader) =>
            Results.Ok(await reader.GeneralViewAsync(CurrentUser.Workspace(http), http.RequestAborted).ConfigureAwait(false)))
            .RequireCapability(Capabilities.ViewQueue);
        settings.MapPut("/general", async (Save body, HttpContext http, SettingsCommands run) =>
            body is { BaseVersion: { } version, Document: { } document }
                ? Answer(await run.SaveGeneralAsync(Caller(http), version, document.GetRawText(), http.RequestAborted).ConfigureAwait(false))
                : Bad("Send baseVersion and document."))
            .RequireCapability(Capabilities.EditPolicy);

        const string tab = "/{tab:regex(^(" + SettingsTabs.General + "|" + SettingsTabs.Schedules + ")$)}";
        settings.MapGet(tab + "/versions", async (string tab, HttpContext http, SettingsReader reader) =>
            Results.Ok(await reader.VersionsAsync(CurrentUser.Workspace(http), tab, http.RequestAborted).ConfigureAwait(false)))
            .RequireCapability(Capabilities.EditSettings);
        settings.MapPost(tab + "/restore", async (string tab, Restore body, HttpContext http, SettingsCommands run) =>
            body is { Version: { } version, BaseVersion: { } baseVersion }
                ? Answer(await run.RestoreAsync(Caller(http), tab, version, baseVersion, http.RequestAborted).ConfigureAwait(false))
                : Bad("Send version and baseVersion."))
            .RequireCapability(Capabilities.RestoreSettings);
    }

    private static SettingsCaller Caller(HttpContext http) =>
        new(CurrentUser.Workspace(http), CurrentUser.Id(http.User) ?? throw new InvalidOperationException("No signed-in user."),
            Activity.Current?.TraceId.ToString());

    private static IResult Answer(SettingsOutcome outcome) => outcome.Status switch
    {
        SettingsStatus.Saved => Results.NoContent(),
        SettingsStatus.Invalid => Bad(outcome.Problem!),
        SettingsStatus.NotFound => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such version."),
        _ => Results.Problem(
            statusCode: StatusCodes.Status409Conflict, title: "These settings changed since you opened them. Load the latest copy and try again.",
            type: "urn:partner-os:stale"),
    };

    private static IResult Bad(string title) => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);
}
