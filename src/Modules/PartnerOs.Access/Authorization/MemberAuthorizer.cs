using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;

namespace PartnerOs.Access.Authorization;

/// <summary>The capability matrix of PRD S1 §5.6 over the workspace's members (ADR-0010 §1).</summary>
internal sealed class MemberAuthorizer(AccessDbContext db) : IAuthorizer
{
    /// <summary>The least role that has each capability. Role order: Owner has the most rights.</summary>
    internal static readonly IReadOnlyDictionary<string, Role> Minimum = new Dictionary<string, Role>(StringComparer.Ordinal)
    {
        [Capabilities.ViewQueue] = Role.Viewer,
        [Capabilities.ActOnItems] = Role.Member,
        [Capabilities.RunScans] = Role.Member,
        [Capabilities.EditSettings] = Role.Maintainer,
        [Capabilities.EditPolicy] = Role.Owner,
    };

    public async Task<AccessDecision> CheckAsync(string userId, Guid workspaceId, string capability, CancellationToken cancellationToken) =>
        Decide(await RoleOfAsync(userId, workspaceId, cancellationToken).ConfigureAwait(false), capability);

    public async Task<IReadOnlyList<AccessDecision>> CapabilitiesAsync(string userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var role = await RoleOfAsync(userId, workspaceId, cancellationToken).ConfigureAwait(false);
        return Capabilities.All.Select(c => Decide(role, c)).ToList();
    }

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
