using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Inbox;

namespace PartnerOs.Intake.Tests;

/// <summary>Who can read the inbox, and whether its export still runs (ADR-0022 §5, consequences).</summary>
public sealed class InboxStatusTests : IDisposable
{
    private readonly InboxTestFolder inbox = new();

    public void Dispose() => inbox.Dispose();

    [Fact]
    public void A_folder_someone_else_can_read_is_reported()
    {
        MakePrivate(inbox.Root);
        var status = Status("email", "chat");
        Assert.Empty(status.FoldersOthersCanRead());
        Assert.True(Directory.Exists(Path.Combine(inbox.Root, "chat")));

        LetOthersRead(inbox.Email);

        Assert.Equal([inbox.Email], status.FoldersOthersCanRead());
    }

    [Fact]
    public void Without_a_drop_folder_source_nothing_is_checked_or_created()
    {
        var options = Options.Create(new BridgeOptions { InboxPath = Path.Combine(inbox.Root, "unused") });
        var status = new InboxStatus(Options.Create(new IntakeOptions()), options, new FakeClock(InboxTestFolder.Now));

        Assert.Empty(status.FoldersOthersCanRead());
        Assert.Empty(status.MissedExports());
        Assert.False(Directory.Exists(options.Value.InboxPath));
    }

    [Theory]
    [InlineData(119, false)]
    [InlineData(120, true)]
    public void An_export_is_missed_after_two_intervals(int minutesAgo, bool missed)
    {
        inbox.Put(InboxFolder.MarkerName, string.Empty, InboxTestFolder.Now.AddMinutes(-minutesAgo));

        Assert.Equal(missed, Status("email").MissedExports().Count == 1);
    }

    [Fact]
    public void A_source_never_exported_is_missed_and_a_waiting_file_counts_as_an_export()
    {
        Assert.Equal([new MissedExport("email", null)], Status("email").MissedExports());

        inbox.PutEmail("a");

        Assert.Empty(Status("email").MissedExports());
    }

    private InboxStatus Status(params string[] sources) => new(
        Options.Create(new IntakeOptions { Sources = sources.Select(s => new SourceOptions { Name = s, Kind = SignalOrigins.DropFolder }).ToList() }),
        Options.Create(inbox.Options()), new FakeClock(InboxTestFolder.Now));

    private static void MakePrivate(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(Path.Combine(path, "email"), File.GetUnixFileMode(path));
            return;
        }

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(Rule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl));
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static void LetOthersRead(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.OtherRead);
            return;
        }

        var folder = new DirectoryInfo(path);
        var security = folder.GetAccessControl();
        security.AddAccessRule(Rule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Read));
        folder.SetAccessControl(security);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static FileSystemAccessRule Rule(SecurityIdentifier who, FileSystemRights rights) => new(
        who, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow);
}
