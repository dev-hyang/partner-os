namespace PartnerOs.Access.Contracts;

/// <summary>Capabilities of PRD S1 §5.6, checked server-side by every endpoint (ADR-0010 §1).</summary>
public static class Capabilities
{
    public const string ViewQueue = "queue.view";
    public const string ActOnItems = "queue.act";
    public const string RunScans = "scans.run";
    public const string EditSettings = "settings.edit";
    public const string EditPolicy = "policy.edit";

    public static readonly IReadOnlyList<string> All = [ViewQueue, ActOnItems, RunScans, EditSettings, EditPolicy];
}

/// <param name="Reason">Why not, for the UI's disabled control ("Requires Member"); null when allowed.</param>
public sealed record AccessDecision(string Capability, bool Allowed, string? Reason);

/// <summary>The single server-side check. A disabled button is a convenience, never the control (PRD §5.6).</summary>
public interface IAuthorizer
{
    Task<AccessDecision> CheckAsync(string userId, Guid workspaceId, string capability, CancellationToken cancellationToken);

    /// <summary>Every capability with its decision, for <c>GET /api/v1/me/capabilities</c>.</summary>
    Task<IReadOnlyList<AccessDecision>> CapabilitiesAsync(string userId, Guid workspaceId, CancellationToken cancellationToken);
}
