using System.Security;
using System.Text;

namespace PartnerOs.Intake.Inbox;

/// <summary>
/// One source's folder on disk (ADR-0022 §5): waiting <c>*.json</c> files, <c>processed</c>, <c>rejected</c> and the
/// <c>last-export</c> marker. Only this class moves or deletes inbox files.
/// </summary>
internal sealed class InboxFolder(string inboxRoot, string source)
{
    public const string ProcessedName = "processed";
    public const string RejectedName = "rejected";

    /// <summary>The export touches this file at the end of every run, also when it found nothing.</summary>
    public const string MarkerName = "last-export";

    public string FolderPath { get; } = Path.Combine(inboxRoot, source);

    private string Processed => Path.Combine(FolderPath, ProcessedName);

    private string Rejected => Path.Combine(FolderPath, RejectedName);

    private string Marker => Path.Combine(FolderPath, MarkerName);

    /// <summary>The folder and those of its subfolders that hold source content.</summary>
    public IEnumerable<string> ContentFolders => new[] { FolderPath, Processed, Rejected }.Where(Directory.Exists);

    /// <summary>Waiting files, oldest first. A missing folder has none.</summary>
    public IReadOnlyList<FileInfo> Waiting(int max)
    {
        var folder = new DirectoryInfo(FolderPath);
        return folder.Exists
            ? folder.EnumerateFiles("*.json").OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).Take(max).ToList()
            : [];
    }

    /// <returns>False when the file is in use or was replaced since it was read; it then stays for the next scan.</returns>
    public bool Clear(string name, DateTimeOffset stamp, bool keep, DateTimeOffset now) => Try(() =>
    {
        var file = Unchanged(name, stamp);
        if (file is null)
        {
            return false;
        }

        if (!keep)
        {
            file.Delete();
            return true;
        }

        FolderPrivacy.CreatePrivate(Processed);
        file.MoveTo(Path.Combine(Processed, name), overwrite: true);
        // The retention window starts when the file was ingested, not when it was written.
        file.LastWriteTimeUtc = now.UtcDateTime;
        return true;
    });

    /// <summary>Moves the file to <c>rejected</c> with the reason beside it.</summary>
    public bool Reject(string name, DateTimeOffset stamp, string reason) => Try(() =>
    {
        var file = Unchanged(name, stamp);
        if (file is null)
        {
            return false;
        }

        FolderPrivacy.CreatePrivate(Rejected);
        File.WriteAllText(Path.Combine(Rejected, name + ".reason.txt"), reason, Encoding.UTF8);
        file.MoveTo(Path.Combine(Rejected, name), overwrite: true);
        return true;
    });

    /// <summary>Deletes processed files older than the cutoff.</summary>
    public void PurgeProcessed(DateTimeOffset cutoff)
    {
        var folder = new DirectoryInfo(Processed);
        if (!folder.Exists)
        {
            return;
        }

        foreach (var file in folder.EnumerateFiles("*.json").Where(f => f.LastWriteTimeUtc <= cutoff.UtcDateTime).ToList())
        {
            Try(() =>
            {
                file.Delete();
                return true;
            });
        }
    }

    /// <summary>When the export last ran, as far as the folder shows: the marker, or a newer waiting file.</summary>
    public DateTimeOffset? LastExportAt()
    {
        var times = Waiting(int.MaxValue).Select(f => f.LastWriteTimeUtc).ToList();
        if (File.Exists(Marker))
        {
            times.Add(File.GetLastWriteTimeUtc(Marker));
        }

        return times.Count == 0 ? null : new DateTimeOffset(times.Max(), TimeSpan.Zero);
    }

    /// <summary>Keeps the time of the newest delivered file after that file is gone, for an export that left no marker.</summary>
    public void RememberExport(DateTimeOffset at) => Try(() =>
    {
        if (File.Exists(Marker) && File.GetLastWriteTimeUtc(Marker) >= at.UtcDateTime)
        {
            return true;
        }

        File.WriteAllText(Marker, string.Empty);
        File.SetLastWriteTimeUtc(Marker, at.UtcDateTime);
        return true;
    });

    private FileInfo? Unchanged(string name, DateTimeOffset stamp)
    {
        var file = new FileInfo(Path.Combine(FolderPath, name));
        return file.Exists && file.LastWriteTimeUtc == stamp.UtcDateTime ? file : null;
    }

    private static bool Try(Func<bool> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }
}
