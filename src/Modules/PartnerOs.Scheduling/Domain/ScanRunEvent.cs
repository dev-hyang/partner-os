namespace PartnerOs.Scheduling.Domain;

internal enum RunEventLevel
{
    Info,
    Warn,
    Error,
}

internal enum RunStep
{
    Poll,
    Filter,
    Embed,
    Classify,
    Validate,
    Group,
}

/// <summary>
/// A step event in a run's timeline (PRD S1 §5.4). Created only through the redacting RunEventWriter
/// (week 2), which never accepts a raw source body (ADR-0009 §6).
/// </summary>
internal sealed class ScanRunEvent
{
    public const int MaxMessageLength = 500;

    private ScanRunEvent()
    {
    }

    public long Id { get; private set; }

    public Guid RunId { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public RunEventLevel Level { get; private set; }

    public RunStep Step { get; private set; }

    public string? Source { get; private set; }

    public string Message { get; private set; } = string.Empty;

    public string? TraceId { get; private set; }

    internal static ScanRunEvent Create(
        Guid workspaceId, Guid runId, DateTimeOffset at, RunEventLevel level, RunStep step,
        string? source, string redactedMessage, string? traceId) => new()
    {
        WorkspaceId = workspaceId,
        RunId = runId,
        At = at,
        Level = level,
        Step = step,
        Source = source,
        Message = redactedMessage.Length > MaxMessageLength ? redactedMessage[..MaxMessageLength] : redactedMessage,
        TraceId = traceId,
    };
}
