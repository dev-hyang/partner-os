using PartnerOs.Access.Authorization;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Domain;

namespace PartnerOs.Access.Tests;

/// <summary>The PRD S1 §5.6 capability matrix and the single local account (ADR-0019 §2, condition 2).</summary>
public sealed class AuthorizationTests
{
    [Theory]
    [InlineData(nameof(Role.Viewer), Capabilities.ViewQueue, true)]
    [InlineData(nameof(Role.Viewer), Capabilities.ActOnItems, false)]
    [InlineData(nameof(Role.Member), Capabilities.ActOnItems, true)]
    [InlineData(nameof(Role.Member), Capabilities.RunScans, true)]
    [InlineData(nameof(Role.Member), Capabilities.EditSettings, false)]
    [InlineData(nameof(Role.Maintainer), Capabilities.EditSettings, true)]
    [InlineData(nameof(Role.Maintainer), Capabilities.EditPolicy, false)]
    [InlineData(nameof(Role.Owner), Capabilities.EditPolicy, true)]
    [InlineData(nameof(Role.Maintainer), Capabilities.RestoreSettings, false)]
    [InlineData(nameof(Role.Owner), Capabilities.RestoreSettings, true)]
    [InlineData(nameof(Role.Member), Capabilities.ViewAllAudit, false)]
    [InlineData(nameof(Role.Maintainer), Capabilities.ViewAllAudit, true)]
    public void The_matrix_follows_the_role_order(string role, string capability, bool allowed)
    {
        Assert.Equal(allowed, MemberAuthorizer.Decide(Enum.Parse<Role>(role), capability).Allowed);
    }

    [Fact]
    public void A_refusal_names_the_role_needed()
    {
        Assert.Equal("Requires Maintainer", MemberAuthorizer.Decide(Role.Member, Capabilities.EditSettings).Reason);
        Assert.False(MemberAuthorizer.Decide(null, Capabilities.ViewQueue).Allowed);
        Assert.False(MemberAuthorizer.Decide(Role.Owner, "made.up").Allowed);
    }

    [Fact]
    public void Every_capability_has_a_minimum_role()
    {
        Assert.All(Capabilities.All, c => Assert.True(MemberAuthorizer.Minimum.ContainsKey(c), c));
    }

    [Fact]
    public void The_local_account_accepts_only_its_user_and_password()
    {
        var password = "test-" + Guid.NewGuid().ToString("N");
        var account = new LocalAccount(new LocalAccountOptions { UserId = "local", PasswordHash = LocalAccount.Hash(password) });

        Assert.True(account.Verify("local", password));
        Assert.False(account.Verify("local", password + "x"));
        Assert.False(account.Verify("other", password));
        Assert.False(account.Verify("local", ""));
    }

    [Fact]
    public void Without_a_configured_hash_nobody_signs_in()
    {
        var account = new LocalAccount(new LocalAccountOptions());

        Assert.False(account.Configured);
        Assert.False(account.Verify("local", "anything"));
    }
}
