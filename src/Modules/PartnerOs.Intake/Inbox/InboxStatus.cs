using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Inbox;

internal sealed class InboxStatus(IOptions<IntakeOptions> intake, IOptions<BridgeOptions> bridge, IClock clock) : IInboxStatus
{
    /// <summary>One late export is normal (the laptop was asleep); two is worth a warning.</summary>
    private const int MissedIntervals = 2;

    public IReadOnlyList<string> FoldersOthersCanRead()
    {
        var folders = Folders().Select(f => f.Folder).ToList();
        if (folders.Count == 0)
        {
            return [];
        }

        FolderPrivacy.CreatePrivate(bridge.Value.InboxRoot);
        folders.ForEach(f => FolderPrivacy.CreatePrivate(f.FolderPath));
        return folders.SelectMany(f => f.ContentFolders).Prepend(bridge.Value.InboxRoot).Where(FolderPrivacy.OthersCanReadFolder).ToList();
    }

    public IReadOnlyList<MissedExport> MissedExports()
    {
        var due = clock.UtcNow - (bridge.Value.ExportInterval * MissedIntervals);
        return Folders()
            .Select(f => new MissedExport(f.Source, f.Folder.LastExportAt()))
            .Where(m => m.LastExportAt is null || m.LastExportAt <= due)
            .OrderBy(m => m.Source, StringComparer.Ordinal)
            .ToList();
    }

    private IEnumerable<(string Source, InboxFolder Folder)> Folders() => intake.Value.Sources
        .Where(s => s.Kind == SignalOrigins.DropFolder)
        .Select(s => (s.Name, new InboxFolder(bridge.Value.InboxRoot, s.Name)));
}
