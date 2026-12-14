namespace PartnerOs.Access.Domain;

/// <summary>Human roles (ADR-0010 §1). Order matters: a lower value has more rights.</summary>
internal enum Role
{
    Owner,
    Maintainer,
    Member,
    Viewer,
}

/// <summary>A person in the workspace (PRD S1 §7). Exactly one Owner per workspace (DB-enforced).</summary>
internal sealed class Member
{
    private Member()
    {
    }

    public Guid WorkspaceId { get; private set; }

    public string UserId { get; private set; } = string.Empty;

    public Role Role { get; private set; }

    public string? InvitedBy { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public static Member Join(Guid workspaceId, string userId, Role role, string? invitedBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new Member { WorkspaceId = workspaceId, UserId = userId, Role = role, InvitedBy = invitedBy, JoinedAt = now };
    }

    /// <summary>True when this member's role grants at least <paramref name="minimum"/>.</summary>
    public bool HasAtLeast(Role minimum) => Role <= minimum;
}
