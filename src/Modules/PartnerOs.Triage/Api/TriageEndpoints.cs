using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PartnerOs.Access.Contracts;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Api;

/// <summary><c>/api/v1/candidates</c>: the review queue's read side (ADR-0019 §1, PRD §5.3). Viewers and up.</summary>
internal static class TriageEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var candidates = api.MapGroup("/candidates").RequireCapability(Capabilities.ViewQueue);
        candidates.MapGet("/", ListAsync);
        candidates.MapGet("/{id:guid}", async (Guid id, HttpContext http, QueueReader queue) =>
            await queue.FindAsync(CurrentUser.Workspace(http), id, http.RequestAborted).ConfigureAwait(false) is { } detail
                ? Results.Ok(detail)
                : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such candidate."));
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, QueueReader queue, string? state, string? type, string? urgency, bool? needsHuman, string? source, string? cursor, int? limit,
        string? sort)
    {
        if (!TryState(state, out var parsed))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "state must be open, accepted, dismissed, snoozed or merged.");
        }

        if (!TrySort(sort, out var order))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "sort must be urgency or newest.");
        }

        if (!QueueCursor.TryDecode(cursor, out var after) || after?.Fits(order) == false)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The cursor is not valid; start from the first page.");
        }

        var filter = new QueueFilter(state, Blank(type), Blank(urgency), needsHuman, Blank(source), cursor, limit, order);
        return Results.Ok(await queue.ListAsync(CurrentUser.Workspace(http), filter, after, parsed, http.RequestAborted).ConfigureAwait(false));
    }

    private static bool TrySort(string? text, out QueueSort sort)
    {
        sort = text == "newest" ? QueueSort.Newest : QueueSort.Urgency;
        return string.IsNullOrEmpty(text) || text is "urgency" or "newest";
    }

    private static bool TryState(string? text, out CandidateState state)
    {
        state = CandidateState.Open;
        return string.IsNullOrEmpty(text)
            || (Enum.TryParse(text, ignoreCase: true, out state) && Enum.IsDefined(state) && !text.Any(char.IsDigit));
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
