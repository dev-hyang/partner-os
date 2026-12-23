using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PartnerOs.Access.Contracts;
using PartnerOs.Access.Settings;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;
using PartnerOs.Scheduling.RunLog;

namespace PartnerOs.IntegrationTests;

/// <summary>Run records are kept for the retention window, then removed with their rows and an audit (PRD S1 §5.4, ADR-0009).</summary>
[Trait("Category", "Integration")]
public sealed class RunRetentionTests(PostgresFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static readonly DateTimeOffset Old = Now.AddDays(-91);

    [Fact]
    public async Task Old_finished_runs_go_with_their_rows_and_unacknowledged_failures_and_running_runs_stay()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        var oldDone = Run(workspace, Old, ScanRunStatus.Succeeded);
        var oldAcknowledged = Run(workspace, Old.AddHours(1), ScanRunStatus.Failed, acknowledge: true);
        var oldUnacknowledged = Run(workspace, Old, ScanRunStatus.Partial);
        var oldRunning = Run(workspace, Old, ScanRunStatus.Running);
        var recent = Run(workspace, Now.AddDays(-89), ScanRunStatus.Succeeded);
        await SaveAsync(services, workspace, oldDone, oldAcknowledged, oldUnacknowledged, oldRunning, recent);

        var result = await PurgeAsync(services, workspace);

        Assert.Equal(2, result);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var left = await context.Runs.Where(r => r.WorkspaceId == workspace).Select(r => r.Id).ToListAsync(Ct);
        Assert.Equal(new[] { oldUnacknowledged.Id, oldRunning.Id, recent.Id }.Order(), left.Order());
        Assert.Equal(3, await context.RunSources.CountAsync(s => s.WorkspaceId == workspace, Ct));
        Assert.Equal(3, await context.RunEvents.CountAsync(e => e.WorkspaceId == workspace, Ct));

        var audit = Assert.Single(await AuditsAsync(context, workspace));
        Assert.Equal(("system", "run.retention", "runs"), (audit.GetProperty("Actor").GetString(), audit.GetProperty("Action").GetString(), audit.GetProperty("Target").GetString()));
        Assert.Equal(2, JsonDocument.Parse(audit.GetProperty("Before").GetString()!).RootElement.GetProperty("runs").GetInt32());
        Assert.Equal(90, JsonDocument.Parse(audit.GetProperty("After").GetString()!).RootElement.GetProperty("retentionDays").GetInt32());
    }

    [Fact]
    public async Task An_unacknowledged_failure_is_kept_until_the_cap_then_removed_and_counted_apart()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        var kept = Run(workspace, Now.AddDays(-200), ScanRunStatus.Failed);
        var running = Run(workspace, Now.AddDays(-400), ScanRunStatus.Running);
        var capped = Run(workspace, Now.AddDays(-400), ScanRunStatus.Failed);
        var acknowledged = Run(workspace, Now.AddDays(-400), ScanRunStatus.Failed, acknowledge: true);
        await SaveAsync(services, workspace, kept, running, capped, acknowledged);

        Assert.Equal(2, await PurgeAsync(services, workspace));

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var left = await context.Runs.Where(r => r.WorkspaceId == workspace).Select(r => r.Id).ToListAsync(Ct);
        Assert.Equal(new[] { kept.Id, running.Id }.Order(), left.Order());

        var audit = Assert.Single(await AuditsAsync(context, workspace));
        var before = JsonDocument.Parse(audit.GetProperty("Before").GetString()!).RootElement;
        Assert.Equal((2, 1), (before.GetProperty("runs").GetInt32(), before.GetProperty("unacknowledgedFailures").GetInt32()));
        Assert.Equal(365, JsonDocument.Parse(audit.GetProperty("After").GetString()!).RootElement.GetProperty("unacknowledgedCapDays").GetInt32());
    }

    [Fact]
    public async Task A_workspace_can_keep_runs_for_fewer_days_than_the_instance_but_not_more()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.BuildWithSources(
            db.ConnectionString, settings: new Dictionary<string, string?> { ["Scheduling:RunRetentionDays"] = "60" });
        await SaveAsync(services, workspace, Run(workspace, Now.AddDays(-40), ScanRunStatus.Succeeded));
        Assert.Equal(0, await PurgeAsync(services, workspace));

        await using (var scope = services.CreateAsyncScope())
        {
            var commands = scope.ServiceProvider.GetRequiredService<SettingsCommands>();
            var caller = new SettingsCaller(workspace, "owner", null);
            var tooLong = await commands.SaveAsync(caller, SettingsTabs.General, 0, General(61), Ct);
            Assert.StartsWith("runRetentionDays:", tooLong.Problem, StringComparison.Ordinal);
            Assert.Equal(SettingsStatus.Saved, (await commands.SaveAsync(caller, SettingsTabs.General, 0, General(30), Ct)).Status);
        }

        Assert.Equal(1, await PurgeAsync(services, workspace));
    }

    private static string General(int days) =>
        GeneralDocument.ToJson(new GeneralSettings("Demo", "UTC", new WorkingHours("09:00", "17:00", ["mon"]), days));

    [Fact]
    public async Task A_large_backlog_is_removed_in_batches_with_one_audit_each()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        var runs = Enumerable.Range(0, RunRetention.BatchSize + 1)
            .Select(i => Run(workspace, Old.AddMinutes(-i), ScanRunStatus.Succeeded)).ToArray();
        await SaveAsync(services, workspace, runs);

        Assert.Equal(RunRetention.BatchSize + 1, await PurgeAsync(services, workspace));

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        Assert.Equal(0, await context.Runs.CountAsync(r => r.WorkspaceId == workspace, Ct));
        Assert.Equal(2, (await AuditsAsync(context, workspace)).Count);
    }

    [Theory]
    [InlineData("RunRetentionDays", "3")]
    [InlineData("UnacknowledgedRunCapDays", "89")]
    [InlineData("UnacknowledgedRunCapDays", "3651")]
    public async Task A_retention_setting_outside_its_bounds_is_refused(string setting, string value)
    {
        var settings = new Dictionary<string, string?> { [$"Scheduling:{setting}"] = value };
        await using var services = TestServices.BuildWithSources(db.ConnectionString, settings: settings);

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<SchedulingOptions>>().Value);
        Assert.Contains($"Scheduling:{setting}", error.Message, StringComparison.Ordinal);
    }

    private static ScanRun Run(Guid workspace, DateTimeOffset startedAt, ScanRunStatus status, bool acknowledge = false)
    {
        var run = ScanRun.Start(new RunParameters(workspace, ScanRun.UserTrigger, ["email"]), startedAt);
        if (status != ScanRunStatus.Running)
        {
            run.Finish(status, startedAt.AddMinutes(2));
        }

        if (acknowledge)
        {
            run.Acknowledge(startedAt.AddHours(1));
        }

        return run;
    }

    private static async Task SaveAsync(ServiceProvider services, Guid workspace, params ScanRun[] runs)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.Runs.AddRange(runs);
        await context.SaveChangesAsync(Ct);
        context.RunSources.AddRange(runs.Select(r => ScanRunSource.Begin(workspace, r.Id, "email", null)));
        context.RunEvents.AddRange(runs.Select(r => ScanRunEvent.Create(
            workspace, r.Id, r.StartedAt, RunEventLevel.Info, RunStep.Poll, "email", "Polled 0 items.", null)));
        await context.SaveChangesAsync(Ct);
    }

    private static async Task<int> PurgeAsync(ServiceProvider services, Guid workspace)
    {
        await using var scope = services.CreateAsyncScope();
        var results = await scope.ServiceProvider.GetRequiredService<RunRetention>().PurgeAsync(Ct);
        return results.Where(r => r.WorkspaceId == workspace).Sum(r => r.Runs);
    }

    private static async Task<List<JsonElement>> AuditsAsync(SchedulingDbContext context, Guid workspace)
    {
        var payloads = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.WorkspaceId == workspace).Select(m => m.Payload).ToListAsync(Ct);
        return payloads.Select(p => JsonDocument.Parse(p).RootElement)
            .Where(p => p.GetProperty("Action").GetString() == "run.retention").ToList();
    }
}
