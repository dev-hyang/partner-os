namespace PartnerOs.Intake.Domain;

/// <summary>
/// Where the next poll of a source starts (PRD S1 §5.4: cursor before and after). It is saved in the same
/// transaction as the signals it covers, so a failed scan leaves the cursor where it was.
/// </summary>
internal sealed class SourceCursor
{
    private SourceCursor()
    {
    }

    public Guid WorkspaceId { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string? Cursor { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static SourceCursor Create(Guid workspaceId, string source) => new()
    {
        WorkspaceId = workspaceId,
        Source = source,
    };

    public void Advance(string? cursor, DateTimeOffset now)
    {
        Cursor = cursor;
        UpdatedAt = now;
    }
}
