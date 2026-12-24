using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Tests;

internal sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; } = now;
}

internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Sources => Path.Combine(Root, "eval", "scenarios", "s1", "sources");

    public static string Labels => Path.Combine(Root, "eval", "scenarios", "s1", "labels.json");

    public static string Inbox => Path.Combine(Root, "docs", "inbox");

    public static string SourceFile(string source) => Path.Combine(Sources, $"{source}.json");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PartnerOs.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (PartnerOs.slnx) not found.");
    }
}
