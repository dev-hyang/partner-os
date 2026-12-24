namespace PartnerOs.Intake.Contracts;

/// <summary>State of the connector bridge's inbox (ADR-0022), for the startup guard and the queue banner.</summary>
public interface IInboxStatus
{
    /// <summary>Creates missing inbox folders, then lists every one that someone other than the current user can read.</summary>
    IReadOnlyList<string> FoldersOthersCanRead();

    /// <summary>Drop-folder sources whose export has not run for two intervals or more.</summary>
    IReadOnlyList<MissedExport> MissedExports();
}

/// <param name="LastExportAt">Null when no export of the source has ever been seen.</param>
public sealed record MissedExport(string Source, DateTimeOffset? LastExportAt);
