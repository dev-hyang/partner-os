namespace PartnerOs.Triage.Api;

/// <summary>Body of accept and reopen: the version the reviewer saw.</summary>
internal sealed record VersionRequest(uint Version);

internal sealed record DismissRequest(uint Version, string? Reason);

internal sealed record SnoozeRequest(uint Version, DateTimeOffset? Until);

/// <summary>Merge this Candidate into <see cref="TargetId"/>; both versions must be current.</summary>
internal sealed record MergeRequest(uint Version, Guid TargetId, uint TargetVersion);

/// <summary>Move <see cref="SignalIds"/> to a new open Candidate.</summary>
internal sealed record SplitRequest(uint Version, IReadOnlyList<Guid>? SignalIds);

/// <summary>Correct one classifier field (type, urgency or service) of one member signal.</summary>
internal sealed record CorrectRequest(uint Version, Guid SignalId, string Field, string Value);

/// <param name="Created">The new Candidate of a split.</param>
internal sealed record ActionResponse(Guid Id, string State, uint Version, Guid? Created);

internal enum ActionStatus
{
    Done,
    NotFound,
    Stale,
    Refused,
}

/// <param name="Problem">Why the action was refused, for the reviewer.</param>
internal sealed record ActionOutcome(ActionStatus Status, ActionResponse? Response = null, string? Problem = null)
{
    public static readonly ActionOutcome NotFound = new(ActionStatus.NotFound);

    public static readonly ActionOutcome Stale = new(ActionStatus.Stale);

    public static ActionOutcome Refused(string problem) => new(ActionStatus.Refused, Problem: problem);
}

/// <summary>Who acts, where. The actor id comes from the signed-in user, never from the request body.</summary>
internal sealed record ActionContext(Guid WorkspaceId, string UserId, string? TraceId);

/// <summary>
/// The Candidates batch accept would take now (at most <see cref="BatchRules.MaxItems"/>), and a signed token that
/// names exactly those ids and versions. The accept call needs the token, so the preview cannot be skipped.
/// </summary>
/// <param name="Excluded">How many open Candidates were left out, by reason.</param>
internal sealed record BatchPreview(IReadOnlyList<QueueItem> Items, string Token, IReadOnlyDictionary<string, int> Excluded);

internal sealed record BatchItem(Guid Id, uint Version);

/// <summary>Accept these previewed Candidates: a subset of the token's items is allowed, nothing outside it.</summary>
internal sealed record BatchAcceptRequest(string? Token, IReadOnlyList<BatchItem>? Items);

internal sealed record BatchSkip(Guid Id, string Reason);

internal sealed record BatchResult(IReadOnlyList<ActionResponse> Accepted, IReadOnlyList<BatchSkip> Skipped);
