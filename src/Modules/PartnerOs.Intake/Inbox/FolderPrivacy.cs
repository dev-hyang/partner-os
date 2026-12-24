using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace PartnerOs.Intake.Inbox;

/// <summary>
/// Whether anyone but the current user can read a folder (ADR-0022 §5). On Windows the operating system itself and the
/// machine's administrators do not count: they can read any folder whatever its permissions say.
/// </summary>
internal static class FolderPrivacy
{
    private const UnixFileMode OthersCanRead =
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>Generic rights are not mapped on inherit-only entries, so they are checked as raw bits.</summary>
    private const int GenericRead = unchecked((int)0x80000000);
    private const int GenericAll = 0x10000000;

    public static void CreatePrivate(string path)
    {
        if (Directory.Exists(path))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            // Under the user profile a new folder inherits private permissions; anywhere else the check that follows refuses it.
            Directory.CreateDirectory(path);
            return;
        }

        Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public static bool OthersCanReadFolder(string path) => OperatingSystem.IsWindows()
        ? WindowsReaders(path).Count > 0
        : (File.GetUnixFileMode(path) & OthersCanRead) != 0;

    [SupportedOSPlatform("windows")]
    private static List<SecurityIdentifier> WindowsReaders(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var trusted = new HashSet<SecurityIdentifier>
        {
            identity.User ?? throw new InvalidOperationException("The current Windows user has no security identifier."),
            new(WellKnownSidType.LocalSystemSid, null),
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
            // Placeholder for whoever creates a file inside, which gets its own entry.
            new(WellKnownSidType.CreatorOwnerSid, null),
        };
        return new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow && GrantsRead(r.FileSystemRights))
            .Select(r => (SecurityIdentifier)r.IdentityReference)
            .Where(sid => !trusted.Contains(sid))
            .ToList();
    }

    [SupportedOSPlatform("windows")]
    private static bool GrantsRead(FileSystemRights rights) =>
        ((int)rights & ((int)FileSystemRights.ReadData | GenericRead | GenericAll)) != 0;
}
