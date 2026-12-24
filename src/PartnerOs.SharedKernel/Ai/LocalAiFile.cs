namespace PartnerOs.SharedKernel.Ai;

/// <summary>
/// The machine-specific model settings outside the repository (ADR-0016 §5): gateway URL, key source, extra models.
/// The host and the eval read the same file, over the committed <c>appsettings.json</c>.
/// </summary>
public static class LocalAiFile
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".partner-os", "ai.json");
}
