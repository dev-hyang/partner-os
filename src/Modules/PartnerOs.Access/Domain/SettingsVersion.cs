namespace PartnerOs.Access.Domain;

/// <summary>
/// One saved version of a settings tab (ADR-0010 §3): who, when, the diff and the full snapshot.
/// A restore is itself a new version.
/// </summary>
internal sealed class SettingsVersion
{
    private SettingsVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Tab { get; private set; } = string.Empty;

    public int Version { get; private set; }

    public string ChangedBy { get; private set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>JSON diff against the previous version.</summary>
    public string Diff { get; private set; } = "{}";

    /// <summary>The complete tab document after the change (never contains secrets, ADR-0010 §4).</summary>
    public string Snapshot { get; private set; } = "{}";

    public static SettingsVersion First(Guid workspaceId, string tab, string snapshot, string changedBy, DateTimeOffset now) =>
        Create(workspaceId, tab, 1, snapshot, diff: snapshot, changedBy, now);

    public SettingsVersion Next(string snapshot, string diff, string changedBy, DateTimeOffset now) =>
        Create(WorkspaceId, Tab, Version + 1, snapshot, diff, changedBy, now);

    private static SettingsVersion Create(
        Guid workspaceId, string tab, int version, string snapshot, string diff, string changedBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tab);
        ArgumentException.ThrowIfNullOrWhiteSpace(changedBy);
        return new SettingsVersion
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Tab = tab,
            Version = version,
            Snapshot = snapshot,
            Diff = diff,
            ChangedBy = changedBy,
            ChangedAt = now,
        };
    }
}
