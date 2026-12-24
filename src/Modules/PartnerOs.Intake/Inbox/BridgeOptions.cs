namespace PartnerOs.Intake.Inbox;

/// <summary>The connector bridge (section "Sources:Bridge", ADR-0022).</summary>
internal sealed class BridgeOptions
{
    public const string SectionName = "Sources:Bridge";

    /// <summary>Holds one folder per source. Environment variables such as %USERPROFILE% are expanded.</summary>
    public string InboxPath { get; set; } = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".partner-os", "work", "inbox");

    /// <summary>Days an ingested file is kept in <c>processed</c>; 0 deletes it straight away.</summary>
    public int KeepIngestedDays { get; set; }

    /// <summary>How often the export is scheduled. The queue banner warns after two missed intervals.</summary>
    public TimeSpan ExportInterval { get; set; } = TimeSpan.FromHours(1);

    internal string InboxRoot => Path.GetFullPath(System.Environment.ExpandEnvironmentVariables(InboxPath));

    internal bool IsValid =>
        !string.IsNullOrWhiteSpace(InboxPath) && KeepIngestedDays is >= 0 and <= 365
        && ExportInterval >= TimeSpan.FromMinutes(1) && ExportInterval <= TimeSpan.FromDays(30);
}
