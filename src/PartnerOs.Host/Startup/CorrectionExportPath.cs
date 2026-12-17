using System.Globalization;
using PartnerOs.Host.Environment;

namespace PartnerOs.Host.Startup;

/// <summary>
/// Where corrections may be exported (ADR-0019 §5 and condition 1). Work exports go outside any repository, by default
/// to <c>%USERPROFILE%\.partner-os\work\corrections\</c>: the repository is public, and a git-ignored file is one
/// <c>git add -f</c> away from a push. Demo exports may go to the repository's git-ignored <c>data/</c> folder only.
/// Pure apart from reading which folders exist, so every rule is unit-tested.
/// </summary>
internal static class CorrectionExportPath
{
    public static string Default(InstanceKind kind, string userProfile, string? repository, DateTimeOffset now)
    {
        var name = "corrections-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".jsonl";
        return kind == InstanceKind.Work || repository is null
            ? Path.Combine(userProfile, ".partner-os", kind == InstanceKind.Work ? "work" : "demo", "corrections", name)
            : Path.Combine(repository, "data", "corrections", name);
    }

    /// <summary>Null when <paramref name="path"/> is allowed for the instance; otherwise why not.</summary>
    public static string? Problem(InstanceKind kind, string path)
    {
        var full = Path.GetFullPath(path);
        var repository = RepositoryOf(Path.GetDirectoryName(full));
        if (repository is null)
        {
            return null;
        }

        if (kind == InstanceKind.Work)
        {
            return $"PARTNEROS_ENV=work exports corrections outside the repository; '{full}' is inside '{repository}'.";
        }

        return IsUnder(full, Path.Combine(repository, "data"))
            ? null
            : $"A demo export inside the repository goes to its git-ignored data folder; '{full}' is not under '{Path.Combine(repository, "data")}'.";
    }

    /// <summary>The nearest folder at or above <paramref name="folder"/> that holds <c>.git</c> or <c>PartnerOs.slnx</c>, following links.</summary>
    public static string? RepositoryOf(string? folder)
    {
        for (var dir = folder is null ? null : new DirectoryInfo(folder); dir is not null; dir = dir.Parent)
        {
            if (dir.Exists && dir.LinkTarget is not null && dir.ResolveLinkTarget(returnFinalTarget: true) is DirectoryInfo target)
            {
                return RepositoryOf(target.FullName);
            }

            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git"))
                || File.Exists(Path.Combine(dir.FullName, "PartnerOs.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    private static bool IsUnder(string path, string folder)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, comparison);
    }
}
