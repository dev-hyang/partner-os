namespace PartnerOs.Intake;

/// <summary>Configured sources (section "Intake"). In S1 these come from config; the Sources settings tab replaces this in week 4.</summary>
internal sealed class IntakeOptions
{
    public const string SectionName = "Intake";

    /// <summary>Folder that holds fixture files, relative to the content root.</summary>
    public string FixtureBasePath { get; set; } = string.Empty;

    public List<SourceOptions> Sources { get; set; } = [];

    /// <summary>The lead's own handles and addresses; their messages are dropped by the filter (PRD S1 §5.2 step 2).</summary>
    public List<string> SelfIdentities { get; set; } = [];

    public Matching.MatchingOptions Matching { get; set; } = new();
}

internal sealed class SourceOptions
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Adapter family: "fixture", "drop-folder" or "mcp" (see SignalOrigins).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Fixture file name, relative to <see cref="IntakeOptions.FixtureBasePath"/>. A drop-folder source uses its name as the folder.</summary>
    public string Path { get; set; } = string.Empty;

    public int PageSize { get; set; } = 50;
}
