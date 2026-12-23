using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Contracts;

/// <summary>
/// A module that owns a settings tab's rows changed them (ADR-0020). Access stores the snapshot as the tab's next
/// version. Saved in the owning module's transaction and delivered through its outbox.
/// </summary>
/// <param name="Tab">A name from <see cref="SettingsTabs"/>.</param>
/// <param name="Revision">The owner's per-workspace revision, up by one with every committed change. Access ignores an
/// event at or below the revision it already has, so a late or repeated delivery never becomes the latest version.</param>
/// <param name="Actor"><c>user:&lt;id&gt;</c>.</param>
/// <param name="Snapshot">The complete tab as JSON; never a secret.</param>
/// <param name="RestoredVersion">The settings version this change restored, or null for an ordinary change.</param>
public sealed record SettingsChanged(
    Guid EventId,
    Guid WorkspaceId,
    DateTimeOffset OccurredAt,
    string Tab,
    int Revision,
    string Actor,
    string Snapshot,
    int? RestoredVersion) : IIntegrationEvent
{
    /// <summary>The stable name in the outbox; never a CLR type name.</summary>
    public const string EventName = "settings.changed";
}

/// <summary>The settings tabs of PRD S1 §5.6 built so far, as stored and as used in URLs.</summary>
public static class SettingsTabs
{
    public const string General = "general";
    public const string Schedules = "schedules";
    public const string Sources = "sources";
}
