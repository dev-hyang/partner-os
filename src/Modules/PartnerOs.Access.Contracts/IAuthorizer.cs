namespace PartnerOs.Access.Contracts;

/// <summary>Capabilities of PRD S1 §5.6, checked server-side by every endpoint (ADR-0010 §1).</summary>
public static class Capabilities
{
    public const string ViewQueue = "queue.view";
    public const string ActOnItems = "queue.act";
    public const string RunScans = "scans.run";
    /// <summary>The Maintainer's tabs: Schedules and Sources.</summary>
    public const string EditSettings = "settings.edit";

    /// <summary>The Owner's tabs: General, Members, Agents, Policy.</summary>
    public const string EditPolicy = "policy.edit";

    /// <summary>Bring back an earlier version of any tab (ADR-0010 §3).</summary>
    public const string RestoreSettings = "settings.restore";

    /// <summary>See everyone's audit rows; without it a member sees only their own (CR-011).</summary>
    public const string ViewAllAudit = "audit.all";

    public static readonly IReadOnlyList<string> All = [ViewQueue, ActOnItems, RunScans, EditSettings, EditPolicy, RestoreSettings, ViewAllAudit];
}

/// <param name="Reason">Why not, for the UI's disabled control ("Requires Member"); null when allowed.</param>
public sealed record AccessDecision(string Capability, bool Allowed, string? Reason);

/// <summary>The single server-side check. A disabled button is a convenience, never the control (PRD §5.6).</summary>
public interface IAuthorizer
{
    Task<AccessDecision> CheckAsync(string userId, Guid workspaceId, string capability, CancellationToken cancellationToken);

    /// <summary>Every capability with its decision, for <c>GET /api/v1/me/capabilities</c>.</summary>
    Task<IReadOnlyList<AccessDecision>> CapabilitiesAsync(string userId, Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>
    /// Records a refused call as an audit event with decision <c>deny</c> (ADR-0019 §2).
    /// </summary>
    /// <param name="endpoint">Method and route pattern, for example <c>POST /api/v1/candidates/{id:guid}/accept</c>.
    /// A pattern, not the path, so no ids or query values reach the audit trail.</param>
    Task RecordDenialAsync(string userId, Guid workspaceId, AccessDecision decision, string endpoint, CancellationToken cancellationToken);
}
