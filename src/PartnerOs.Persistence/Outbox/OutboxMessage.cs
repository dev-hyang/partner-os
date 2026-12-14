namespace PartnerOs.Persistence.Outbox;

/// <summary>
/// An integration event stored in the same transaction as the state change that raised it (ADR-0002 §3).
/// Each module keeps its own outbox_messages table in its own schema (ADR-0013).
/// </summary>
public sealed class OutboxMessage
{
    public const int MaxAttempts = 5;

    private OutboxMessage()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    /// <summary>Registered event name (not a CLR type name), resolved through <see cref="IntegrationEventRegistry"/>.</summary>
    public string Type { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage Create(Guid id, Guid workspaceId, string type, string payload, DateTimeOffset occurredAt) =>
        new() { Id = id, WorkspaceId = workspaceId, Type = type, Payload = payload, OccurredAt = occurredAt };

    public void MarkProcessed(DateTimeOffset at)
    {
        ProcessedAt = at;
        LastError = null;
    }

    public void MarkFailed(string errorType)
    {
        Attempts++;
        // Only the exception type is kept: messages can echo payload content (ADR-0009 §6).
        LastError = errorType.Length > 200 ? errorType[..200] : errorType;
    }
}
