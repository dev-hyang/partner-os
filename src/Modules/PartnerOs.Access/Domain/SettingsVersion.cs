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

    /// <summary>The changed fields against the previous version, as <c>[{path, before, after}]</c>.</summary>
    public string Diff { get; private set; } = "{}";

    /// <summary>The complete tab document after the change (never contains secrets, ADR-0010 §4).</summary>
    public string Snapshot { get; private set; } = "{}";

    /// <summary>
    /// The owning module's revision for a tab kept as rows elsewhere (ADR-0020): orders the versions and links a run to
    /// the one it used. Null for documents Access owns.
    /// </summary>
    public int? SourceRevision { get; private set; }

    /// <summary>The version this one brought back, when it is a restore.</summary>
    public int? RestoredFrom { get; private set; }

    /// <param name="previous">The tab's latest version, or null for the first.</param>
    public static SettingsVersion After(
        SettingsVersion? previous, Guid workspaceId, string tab, string snapshot, string diff, string changedBy, DateTimeOffset now,
        int? sourceRevision = null, int? restoredFrom = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tab);
        ArgumentException.ThrowIfNullOrWhiteSpace(changedBy);
        return new SettingsVersion
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Tab = tab,
            Version = (previous?.Version ?? 0) + 1,
            Snapshot = snapshot,
            Diff = diff,
            ChangedBy = changedBy,
            ChangedAt = now,
            SourceRevision = sourceRevision,
            RestoredFrom = restoredFrom,
        };
    }
}
