using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;
using PartnerOs.Audit.Contracts;
using PartnerOs.Persistence.Outbox;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Authorization;

/// <summary>The capability matrix of PRD S1 §5.6 over the workspace's members (ADR-0010 §1).</summary>
internal sealed class MemberAuthorizer(AccessDbContext db, IntegrationEventRegistry events, IClock clock) : IAuthorizer
{
    /// <summary>The least role that has each capability. Role order: Owner has the most rights.</summary>
    internal static readonly IReadOnlyDictionary<string, Role> Minimum = new Dictionary<string, Role>(StringComparer.Ordinal)
    {
        [Capabilities.ViewQueue] = Role.Viewer,
        [Capabilities.ActOnItems] = Role.Member,
        [Capabilities.RunScans] = Role.Member,
        [Capabilities.EditSettings] = Role.Maintainer,
        [Capabilities.EditPolicy] = Role.Owner,
        [Capabilities.RestoreSettings] = Role.Owner,
        [Capabilities.ViewAllAudit] = Role.Maintainer,
    };

    public async Task<AccessDecision> CheckAsync(string userId, Guid workspaceId, string capability, CancellationToken cancellationToken) =>
        Decide(await RoleOfAsync(userId, workspaceId, cancellationToken).ConfigureAwait(false), capability);

    public async Task<IReadOnlyList<AccessDecision>> CapabilitiesAsync(string userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var role = await RoleOfAsync(userId, workspaceId, cancellationToken).ConfigureAwait(false);
        return Capabilities.All.Select(c => Decide(role, c)).ToList();
    }

    public async Task RecordDenialAsync(string userId, Guid workspaceId, AccessDecision decision, string endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var details = JsonSerializer.Serialize(new { capability = decision.Capability, reason = decision.Reason });
        db.AddIntegrationEvent(events, new AuditRequested(
            Guid.CreateVersion7(), workspaceId, clock.UtcNow, $"user:{userId}", AuditRequested.AccessDenied, Clip(endpoint, 500),
            Level: 0, Decision: "deny", Before: null, After: details, TraceId: System.Diagnostics.Activity.Current?.TraceId.ToString()));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;

    internal static AccessDecision Decide(Role? role, string capability)
    {
        if (!Minimum.TryGetValue(capability, out var minimum))
        {
            return new AccessDecision(capability, false, "Unknown capability");
        }

        if (role is null)
        {
            return new AccessDecision(capability, false, "Not a member of this workspace");
        }

        return role.Value <= minimum
            ? new AccessDecision(capability, true, null)
            : new AccessDecision(capability, false, "Requires " + minimum);
    }

    private async Task<Role?> RoleOfAsync(string userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var member = await db.Members.AsNoTracking()
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, cancellationToken)
            .ConfigureAwait(false);
        return member?.Role;
    }
}
