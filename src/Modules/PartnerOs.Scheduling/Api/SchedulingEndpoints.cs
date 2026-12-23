using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Scheduling.Api;

/// <summary>
/// <c>/api/v1/schedules</c> and <c>/api/v1/runs</c> (PRD S1 §5.4), on the ADR-0019 API group: session cookie,
/// antiforgery on every unsafe call, and a server-side capability check that audits each refusal.
/// Viewers read; Members scan, retry, cancel and acknowledge; Maintainers change schedules (PRD §5.6).
/// </summary>
internal static class SchedulingEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var read = api.MapGroup("").RequireCapability(Capabilities.ViewQueue);
        read.MapGet("/schedules", async (HttpContext http, ScheduleReader reader) =>
            Results.Ok(await reader.ListAsync(CurrentUser.Workspace(http), http.RequestAborted).ConfigureAwait(false)));
        read.MapGet("/schedules/next", (string? cron, string? timeZone, ScheduleReader reader) =>
        {
            var (fires, problem) = reader.Next(cron, timeZone);
            return fires is null ? Bad(problem!) : Results.Ok(fires);
        });
        read.MapGet("/runs", ListRunsAsync);
        read.MapGet("/runs/banner", async (HttpContext http, RunReader reader) =>
            Results.Ok(await reader.BannerAsync(CurrentUser.Workspace(http), http.RequestAborted).ConfigureAwait(false)));
        read.MapGet("/runs/{id:guid}", async (Guid id, HttpContext http, RunReader reader) =>
            await reader.FindAsync(CurrentUser.Workspace(http), id, http.RequestAborted).ConfigureAwait(false) is { } detail
                ? Results.Ok(detail)
                : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such run."));

        var edit = api.MapGroup("/schedules").RequireCapability(Capabilities.EditSettings);
        edit.MapPost("", (ScheduleRequest body, HttpContext http, ScheduleCommands run) =>
            Answer(run.CreateAsync(Caller(http), body, http.RequestAborted)));
        edit.MapPut("/{id:guid}", (Guid id, ScheduleRequest body, HttpContext http, ScheduleCommands run) =>
            Answer(run.UpdateAsync(Caller(http), id, body, http.RequestAborted)));
        edit.MapPost("/pause-all", (HttpContext http, ScheduleCommands run) =>
            Answer(run.SetPausedAsync(Caller(http), paused: true, http.RequestAborted)));
        edit.MapPost("/resume-all", (HttpContext http, ScheduleCommands run) =>
            Answer(run.SetPausedAsync(Caller(http), paused: false, http.RequestAborted)));

        var control = api.MapGroup("/runs").RequireCapability(Capabilities.RunScans);
        control.MapPost("", (ScanNowBody body, HttpContext http, RunCommands run) =>
            Answer(run.ScanNowAsync(Caller(http), body, http.RequestAborted), StatusCodes.Status202Accepted));
        control.MapPost("/{id:guid}/retry", (Guid id, HttpContext http, RunCommands run) =>
            Answer(run.RetryAsync(Caller(http), id, http.RequestAborted), StatusCodes.Status202Accepted));
        control.MapPost("/{id:guid}/cancel", (Guid id, HttpContext http, RunCommands run) =>
            Answer(run.CancelAsync(Caller(http), id, http.RequestAborted), StatusCodes.Status202Accepted));
        control.MapPost("/{id:guid}/acknowledge", (Guid id, HttpContext http, RunCommands run) =>
            Answer(run.AcknowledgeAsync(Caller(http), id, http.RequestAborted)));
    }

    private static async Task<IResult> ListRunsAsync(HttpContext http, RunReader reader, string? cursor) =>
        TimeCursor.TryDecode(cursor, out var before)
            ? Results.Ok(await reader.ListAsync(CurrentUser.Workspace(http), before, http.RequestAborted).ConfigureAwait(false))
            : Bad("The cursor is not valid; start from the first page.");

    private static Caller Caller(HttpContext http) =>
        new(CurrentUser.Workspace(http), CurrentUser.Id(http.User) ?? throw new InvalidOperationException("No signed-in user."),
            Activity.Current?.TraceId.ToString());

    private static async Task<IResult> Answer(Task<CommandOutcome> pending, int okStatus = StatusCodes.Status200OK)
    {
        var outcome = await pending.ConfigureAwait(false);
        return outcome.Status switch
        {
            CommandStatus.Done => okStatus == StatusCodes.Status202Accepted ? Results.Accepted(value: outcome.Response) : Results.Ok(outcome.Response),
            CommandStatus.Invalid => Bad(outcome.Problem!),
            CommandStatus.NotFound => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found."),
            CommandStatus.Stale => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "This schedule changed since you opened it. Load the latest copy and try again.",
                type: "urn:partner-os:stale"),
            CommandStatus.Busy => Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: outcome.Problem),
            _ => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: outcome.Problem, type: "urn:partner-os:refused"),
        };
    }

    private static IResult Bad(string title) => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);
}
