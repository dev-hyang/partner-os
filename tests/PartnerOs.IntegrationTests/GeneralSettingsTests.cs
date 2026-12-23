using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Access.Settings;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.IntegrationTests;

/// <summary>A settings document Access owns (ADR-0010 §3, US-9): saved with a base version, audited, listed and restored.</summary>
[Trait("Category", "Integration")]
public sealed class GeneralSettingsTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saves_are_versioned_a_stale_one_conflicts_and_the_defaults_can_be_restored()
    {
        var caller = new SettingsCaller(Guid.NewGuid(), "owner", null);
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var commands = scope.ServiceProvider.GetRequiredService<SettingsCommands>();
        var reader = scope.ServiceProvider.GetRequiredService<SettingsReader>();
        var defaults = await reader.GeneralViewAsync(caller.WorkspaceId, Ct);
        var changed = GeneralDocument.ToJson(defaults.Document with { Name = " Demo team ", RunRetentionDays = 30 });

        Assert.Equal(SettingsStatus.Saved, (await commands.SaveAsync(caller, SettingsTabs.General, 0, changed, Ct)).Status);
        Assert.Equal(SettingsStatus.Stale, (await commands.SaveAsync(caller, SettingsTabs.General, 0, changed, Ct)).Status);
        Assert.Equal(SettingsStatus.Invalid, (await commands.SaveAsync(caller, SettingsTabs.General, 2, "{}", Ct)).Status);
        var saved = await reader.GeneralViewAsync(caller.WorkspaceId, Ct);
        Assert.Equal(SettingsStatus.Stale, (await commands.RestoreAsync(caller, SettingsTabs.General, 1, 1, Ct)).Status);
        Assert.Equal(SettingsStatus.Saved, (await commands.RestoreAsync(caller, SettingsTabs.General, 1, 2, Ct)).Status);

        Assert.Equal((0, "Partner OS", 90), (defaults.Version, defaults.Document.Name, defaults.Document.RunRetentionDays));
        Assert.Equal((2, "Demo team", 30), (saved.Version, saved.Document.Name, saved.Document.RunRetentionDays));
        Assert.Equal(90, (await reader.GeneralAsync(caller.WorkspaceId, Ct))!.RunRetentionDays);
        var versions = (await reader.VersionsAsync(caller.WorkspaceId, SettingsTabs.General, Ct)).Versions;
        Assert.Equal([(3, "user:owner", 1), (2, "user:owner", null), (1, "system", (int?)null)], versions.Select(v => (v.Version, v.ChangedBy, v.RestoredFrom)));
        Assert.Equal(["name", "runRetentionDays"], versions[1].Changes.EnumerateArray().Select(c => c.GetProperty("path").GetString()).Order());
        var audits = await scope.ServiceProvider.GetRequiredService<AccessDbContext>().Set<OutboxMessage>()
            .Where(m => m.WorkspaceId == caller.WorkspaceId).CountAsync(Ct);
        Assert.Equal(2, audits);
    }
}
