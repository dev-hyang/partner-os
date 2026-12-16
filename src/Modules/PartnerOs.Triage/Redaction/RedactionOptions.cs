namespace PartnerOs.Triage.Redaction;

/// <summary>
/// ADR-0018 settings, bound from the instance's own configuration (<c>Redaction</c> section). In the work instance the
/// lists come from its local config and database only, never from this repository; the demo lists are synthetic.
/// </summary>
internal sealed class RedactionOptions
{
    public const string Section = "Redaction";

    /// <summary>On by default (demo measures it); the work instance refuses to start without it (ADR-0018 §1).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>A signal whose body is more than this share code is not sent (needs_human code_heavy, ADR-0018 §5).</summary>
    public double CodeHeavyRatio { get; set; } = 0.5;

    public RedactionLists Lists { get; set; } = new();
}

internal sealed class RedactionLists
{
    /// <summary>Team members and other known people, each with aliases (handles, first names).</summary>
    public List<NamedEntry> People { get; set; } = [];

    public List<NamedEntry> Customers { get; set; } = [];

    /// <summary>Project and product code names.</summary>
    public List<NamedEntry> Projects { get; set; } = [];

    /// <summary>Internal host names, matched whole.</summary>
    public List<string> Hosts { get; set; } = [];

    /// <summary>Internal domains: the domain and any host under it become a host token.</summary>
    public List<string> Domains { get; set; } = [];
}

internal sealed class NamedEntry
{
    public string Name { get; set; } = "";

    public List<string> Aliases { get; set; } = [];
}
