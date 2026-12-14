namespace PartnerOs.SharedKernel;

/// <summary>S1 runs one workspace per instance; every table still carries workspace_id (ADR-0011 §3).</summary>
public static class Workspaces
{
    public static readonly Guid Default = new("00000000-0000-0000-0000-000000000001");
}
