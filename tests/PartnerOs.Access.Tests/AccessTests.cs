using PartnerOs.Access.Domain;
using PartnerOs.SharedKernel;

namespace PartnerOs.Access.Tests;

public sealed class AccessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Owner", "Maintainer", true)]
    [InlineData("Maintainer", "Maintainer", true)]
    [InlineData("Member", "Maintainer", false)]
    [InlineData("Viewer", "Member", false)]
    public void Role_order_matches_the_capability_matrix(string role, string minimum, bool expected)
    {
        var member = Member.Join(Workspaces.Default, "user-1", Enum.Parse<Role>(role), invitedBy: null, Now);

        Assert.Equal(expected, member.HasAtLeast(Enum.Parse<Role>(minimum)));
    }

    [Fact]
    public void Each_save_creates_the_next_version_with_who_and_when()
    {
        var first = SettingsVersion.After(null, Workspaces.Default, "general", """{"name":"Demo"}""", "[]", "user:owner", Now);

        var second = SettingsVersion.After(
            first, Workspaces.Default, "general", """{"name":"Fabrikam"}""", "[]", "user:owner", Now.AddHours(1), restoredFrom: 1);

        Assert.Equal(1, first.Version);
        Assert.Equal(2, second.Version);
        Assert.Equal(("general", (int?)1), (second.Tab, second.RestoredFrom));
        Assert.Equal(Now.AddHours(1), second.ChangedAt);
        Assert.NotEqual(first.Id, second.Id);
    }
}
