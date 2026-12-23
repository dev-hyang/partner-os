namespace PartnerOs.Access.Contracts;

/// <summary>Settings documents Access owns, for the modules that act on them (ADR-0020 "Pattern for the other tabs").</summary>
public interface IWorkspaceSettings
{
    /// <summary>The General tab, or null when nobody has saved it; the caller then uses its own defaults.</summary>
    Task<GeneralSettings?> GeneralAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>The sources an Owner turned off (Settings → Sources). Read when a scan starts, so no restart is needed.</summary>
    Task<IReadOnlySet<string>> TurnedOffSourcesAsync(Guid workspaceId, CancellationToken cancellationToken);
}

/// <summary>The General tab (PRD S1 §5.6).</summary>
/// <param name="TimeZone">IANA time zone id, for example America/Chicago.</param>
/// <param name="RunRetentionDays">Days a run record is kept; it can only shorten the instance's window (ADR-0010 §2).</param>
public sealed record GeneralSettings(string Name, string TimeZone, WorkingHours WorkingHours, int RunRetentionDays);

/// <param name="Start">24-hour <c>HH:mm</c>, in the workspace's time zone.</param>
/// <param name="Days"><c>mon</c> to <c>sun</c>.</param>
public sealed record WorkingHours(string Start, string End, IReadOnlyList<string> Days);
