namespace PartnerOs.Intake.Fixtures;

internal static class FixturePaths
{
    public static string Resolve(string contentRoot, string basePath, string file) =>
        Path.GetFullPath(Path.Combine(contentRoot, basePath, file));
}
