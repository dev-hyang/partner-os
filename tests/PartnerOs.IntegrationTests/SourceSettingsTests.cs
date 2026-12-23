using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Persistence;
using PartnerOs.Access.Settings;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.IntegrationTests;

/// <summary>The Sources tab's on/off switch (PRD S1 §5.6): versioned, audited, and read by the next scan without a restart.</summary>
[Trait("Category", "Integration")]
public sealed class SourceSettingsTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Switch(string source, bool on) => $$"""{"sources":[{"id":"{{source}}","enabled":{{(on ? "true" : "false")}}}]}""";

    [Fact]
    public async Task A_source_turned_off_is_left_out_of_the_next_scan_and_scanned_again_once_on()
    {
        var caller = new SettingsCaller(Guid.NewGuid(), "owner", null);
        await using var services = TestServices.BuildWithSources(db.ConnectionString);

        Assert.Equal(SettingsStatus.Saved, (await SaveAsync(services, caller, 0, Switch("chat", false))).Status);
        var without = await ScanAsync(services, caller.WorkspaceId);
        var onlyChat = await ScanAsync(services, caller.WorkspaceId, "chat");
        var view = await ViewAsync(services, caller.WorkspaceId);
        Assert.Equal(SettingsStatus.Saved, (await SaveAsync(services, caller, 2, Switch("chat", true))).Status);
        var again = await ScanAsync(services, caller.WorkspaceId, "chat");

        Assert.Equal("succeeded", without.Status);
        Assert.Equal(("skipped", "turned off in settings"), without.Sources.Where(s => s.Source == "chat").Select(s => (s.Status, s.Error)).Single());
        Assert.All(without.Sources.Where(s => s.Source != "chat"), s => Assert.Equal("succeeded", s.Status));
        Assert.Equal("skipped", onlyChat.Status);
        Assert.Equal(["chat", "email", "mr", "tracker"], view.Sources.Select(s => s.Name));
        Assert.Equal((false, null), view.Sources.Where(s => s.Name == "chat").Select(s => (s.Enabled, s.LastScan)).Single());
        Assert.Equal((true, without.RunId, "succeeded"), view.Sources.Where(s => s.Name == "email").Select(s => (s.Enabled, s.LastScan!.RunId, s.LastScan.Status)).Single());
        Assert.Equal("succeeded", again.Status);
        Assert.True(again.Sources.Single().Fetched > 0);
    }

    [Fact]
    public async Task Each_switch_is_a_version_with_its_audit_and_a_restore_brings_the_switches_back()
    {
        var caller = new SettingsCaller(Guid.NewGuid(), "owner", null);
        await using var services = TestServices.BuildWithSources(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<SettingsReader>();

        await SaveAsync(services, caller, 0, Switch("email", false));
        Assert.Equal(SettingsStatus.Stale, (await SaveAsync(services, caller, 0, Switch("mr", false))).Status);
        Assert.Equal(SettingsStatus.Invalid, (await SaveAsync(services, caller, 2, Switch("pager", false))).Status);
        Assert.Equal(SettingsStatus.Invalid, (await SaveAsync(services, caller, 2, "{}")).Status);
        var off = await reader.TurnedOffSourcesAsync(caller.WorkspaceId, Ct);
        var restored = await scope.ServiceProvider.GetRequiredService<SettingsCommands>().RestoreAsync(caller, SettingsTabs.Sources, 1, 2, Ct);

        Assert.Equal(["email"], off);
        Assert.Equal(SettingsStatus.Saved, restored.Status);
        Assert.Empty(await reader.TurnedOffSourcesAsync(caller.WorkspaceId, Ct));
        var versions = (await reader.VersionsAsync(caller.WorkspaceId, SettingsTabs.Sources, Ct)).Versions;
        Assert.Equal([(3, (int?)1), (2, null), (1, null)], versions.Select(v => (v.Version, v.RestoredFrom)));
        Assert.Equal("sources[email].enabled", versions[1].Changes.EnumerateArray().Single().GetProperty("path").GetString());
        var audits = await scope.ServiceProvider.GetRequiredService<AccessDbContext>().Set<OutboxMessage>()
            .Where(m => m.WorkspaceId == caller.WorkspaceId).Select(m => m.Payload).ToListAsync(Ct);
        Assert.Equal(2, audits.Count);
        Assert.All(audits, a => Assert.Contains("settings:sources", a, StringComparison.Ordinal));
    }

    private static async Task<SettingsOutcome> SaveAsync(ServiceProvider services, SettingsCaller caller, int baseVersion, string json)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SettingsCommands>().SaveAsync(caller, SettingsTabs.Sources, baseVersion, json, Ct);
    }

    private static async Task<SourcesView> ViewAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SourcesReader>().SourcesAsync(workspace, Ct);
    }

    private static async Task<ScanRunSummary> ScanAsync(ServiceProvider services, Guid workspace, params string[] sources)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IScanService>().RunAsync(new ScanNowRequest(workspace, sources), Ct);
    }
}
