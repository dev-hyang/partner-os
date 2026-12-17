namespace PartnerOs.Scheduling.Api;

internal enum CommandStatus
{
    Done,
    Invalid,
    NotFound,
    Stale,
    Refused,
    Busy,
}

/// <summary>What a schedule or run command did; the endpoints turn it into 200, 400, 404, 409 or 503.</summary>
internal sealed record CommandOutcome(CommandStatus Status, object? Response = null, string? Problem = null)
{
    public static readonly CommandOutcome NotFound = new(CommandStatus.NotFound);
    public static readonly CommandOutcome Stale = new(CommandStatus.Stale);

    public static CommandOutcome Done(object? response) => new(CommandStatus.Done, response);

    public static CommandOutcome Invalid(string problem) => new(CommandStatus.Invalid, Problem: problem);

    public static CommandOutcome Refused(string problem) => new(CommandStatus.Refused, Problem: problem);

    public static CommandOutcome Busy(string problem) => new(CommandStatus.Busy, Problem: problem);
}
