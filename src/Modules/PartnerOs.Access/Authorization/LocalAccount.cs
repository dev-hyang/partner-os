using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Domain;
using PartnerOs.Access.Persistence;

namespace PartnerOs.Access.Authorization;

/// <summary>
/// The single local account of the demo and of the S1 work pilot (ADR-0010 §5, ADR-0019 condition 2), section
/// "Auth:LocalAccount". The password hash comes from user secrets or <c>.env</c>, never from the repository.
/// </summary>
internal sealed class LocalAccountOptions
{
    public const string Section = "Auth:LocalAccount";

    public string UserId { get; set; } = "local";

    /// <summary>An ASP.NET Core Identity v3 hash (PBKDF2); <c>PartnerOs.Host hash-password</c> prints one.</summary>
    public string? PasswordHash { get; set; }
}

internal sealed class LocalAccount(LocalAccountOptions options)
{
    private static readonly PasswordHasher<string> Hasher = new();

    public string UserId => options.UserId;

    public bool Configured => !string.IsNullOrWhiteSpace(options.PasswordHash);

    /// <summary>True when this is the configured account; false for everyone when no hash is set.</summary>
    public bool Is(string userId) => Configured && string.Equals(userId, options.UserId, StringComparison.Ordinal);

    /// <summary>True only for the configured user with the right password; false when no hash is set.</summary>
    public bool Verify(string userId, string password)
    {
        if (!Is(userId) || string.IsNullOrEmpty(password))
        {
            return false;
        }

        return Hasher.VerifyHashedPassword(options.UserId, options.PasswordHash!, password) != PasswordVerificationResult.Failed;
    }

    public static string Hash(string password) => Hasher.HashPassword(string.Empty, password);

    /// <summary>Makes the local account the workspace's Owner when the workspace has none yet (first start).</summary>
    public async Task EnsureOwnerAsync(AccessDbContext db, Guid workspaceId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.Members.AnyAsync(m => m.WorkspaceId == workspaceId && m.Role == Role.Owner, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        db.Members.Add(Member.Join(workspaceId, options.UserId, Role.Owner, invitedBy: null, now));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
