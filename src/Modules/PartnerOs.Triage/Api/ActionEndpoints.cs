using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Api;

/// <summary>
/// <c>POST /api/v1/candidates/{id}/…</c>: the review actions (ADR-0019 §3, PRD §5.3). Members and up. Every body
/// carries the version the reviewer saw; a stale one gets 409 and the UI reloads the item.
/// </summary>
internal static class ActionEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var actions = api.MapGroup("/candidates/{id:guid}").RequireCapability(Capabilities.ActOnItems);
        actions.MapPost("/accept", (Guid id, VersionRequest body, HttpContext http, CandidateActions run) =>
            Answer(run.AcceptAsync(Context(http), id, body.Version, http.RequestAborted)));
        actions.MapPost("/reopen", (Guid id, VersionRequest body, HttpContext http, CandidateActions run) =>
            Answer(run.ReopenAsync(Context(http), id, body.Version, http.RequestAborted)));
        actions.MapPost("/dismiss", (Guid id, DismissRequest body, HttpContext http, CandidateActions run) =>
            string.IsNullOrWhiteSpace(body.Reason)
                ? Task.FromResult(Bad("A dismissal needs a reason."))
                : Answer(run.DismissAsync(Context(http), id, body.Version, body.Reason, http.RequestAborted)));
        actions.MapPost("/snooze", (Guid id, SnoozeRequest body, HttpContext http, CandidateActions run) =>
            body.Until is not { } until
                ? Task.FromResult(Bad("Snooze needs an until date."))
                : Answer(run.SnoozeAsync(Context(http), id, body.Version, until, http.RequestAborted)));
        actions.MapPost("/merge", (Guid id, MergeRequest body, HttpContext http, CandidateActions run) =>
            Answer(run.MergeAsync(Context(http), id, body, http.RequestAborted)));
        actions.MapPost("/split", (Guid id, SplitRequest body, HttpContext http, CandidateActions run) =>
            body.SignalIds is not { Count: > 0 } chosen
                ? Task.FromResult(Bad("Choose one or more signals to split off."))
                : Answer(run.SplitAsync(Context(http), id, body.Version, chosen, http.RequestAborted)));
        actions.MapPost("/correct", (Guid id, CorrectRequest body, HttpContext http, CandidateActions run) =>
            CorrectionFields.Problem(body.Field, body.Value) is { } problem
                ? Task.FromResult(Bad(problem))
                : Answer(run.CorrectAsync(Context(http), id, body, http.RequestAborted)));
    }

    /// <summary>Batch accept (ADR-0019 §6): preview first, then accept with the preview's token.</summary>
    public static void MapBatch(IEndpointRouteBuilder api)
    {
        var batch = api.MapGroup("/candidates/batch-accept").RequireCapability(Capabilities.ActOnItems);
        batch.MapPost("/preview", async (HttpContext http, BatchAccept run) =>
            Results.Ok(await run.PreviewAsync(Context(http), http.RequestAborted).ConfigureAwait(false)));
        batch.MapPost("", async (BatchAcceptRequest body, HttpContext http, BatchAccept run) =>
            await run.AcceptAsync(Context(http), body, http.RequestAborted).ConfigureAwait(false) is { } result
                ? Results.Ok(result)
                : Bad("Preview the batch again: the token is missing, expired or does not cover these items (at most 20)."));
    }

    private static ActionContext Context(HttpContext http) =>
        new(CurrentUser.Workspace(http), CurrentUser.Id(http.User) ?? throw new InvalidOperationException("No signed-in user."),
            Activity.Current?.TraceId.ToString());

    private static async Task<IResult> Answer(Task<ActionOutcome> pending)
    {
        var outcome = await pending.ConfigureAwait(false);
        return outcome.Status switch
        {
            ActionStatus.Done => Results.Ok(outcome.Response),
            ActionStatus.NotFound => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such candidate."),
            ActionStatus.Stale => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "This candidate changed since you loaded it. Reload it and try again.",
                type: "urn:partner-os:stale"),
            _ => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: outcome.Problem, type: "urn:partner-os:refused"),
        };
    }

    private static IResult Bad(string title) => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);
}
