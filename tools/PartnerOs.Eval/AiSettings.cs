using Microsoft.Extensions.Configuration;
using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Eval;

/// <summary>
/// The model catalog (ADR-0016 §5): the committed defaults in the host's appsettings.json, overridden by a local
/// file outside the repository that holds the machine-specific part (gateway URL, key source, extra models).
/// </summary>
internal static class AiSettings
{
    public static string DefaultLocalFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".partner-os", "ai.json");

    /// <param name="localFile">An explicit local file (must exist); null uses <see cref="DefaultLocalFile"/> if present.</param>
    public static ModelCatalogOptions Load(string repoRoot, string? localFile)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(repoRoot, "src", "PartnerOs.Host", "appsettings.json"), optional: false)
            .AddJsonFile(Path.GetFullPath(localFile ?? DefaultLocalFile), optional: localFile is null)
            .Build();
        var catalog = new ModelCatalogOptions();
        configuration.GetSection(ModelCatalogOptions.Section).Bind(catalog);
        return catalog;
    }
}
