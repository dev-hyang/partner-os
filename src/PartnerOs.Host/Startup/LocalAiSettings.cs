using Microsoft.Extensions.Configuration.Json;
using PartnerOs.SharedKernel.Ai;

namespace PartnerOs.Host.Startup;

/// <summary>
/// Adds the local model settings to the host with the eval's precedence (CR-012 §3): over the committed
/// <c>appsettings.json</c>, under the instance's own file, environment variables and the command line.
/// </summary>
internal static class LocalAiSettings
{
    /// <summary>Another file (which must exist) instead of the default, or <see cref="None"/> for the committed settings only.</summary>
    public const string VariableName = "PARTNEROS_AI_SETTINGS";

    public const string None = "none";

    public static void AddLocalAiSettings(this ConfigurationManager configuration)
    {
        var chosen = configuration[VariableName];
        if (string.Equals(chosen, None, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Insert(configuration, string.IsNullOrWhiteSpace(chosen) ? null : chosen);
    }

    private static void Insert(ConfigurationManager builder, string? chosen)
    {
        var source = new JsonConfigurationSource { Path = Path.GetFullPath(chosen ?? LocalAiFile.DefaultPath), Optional = chosen is null };
        source.ResolveFileProvider();
        var lastJson = builder.Sources.ToList().FindLastIndex(s => s is JsonConfigurationSource);
        builder.Sources.Insert(lastJson + 1, source);
    }
}
