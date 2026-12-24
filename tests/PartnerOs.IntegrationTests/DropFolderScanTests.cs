using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.Access.Contracts;
using PartnerOs.Scheduling.Api;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Persistence;

namespace PartnerOs.IntegrationTests;

/// <summary>The connector bridge end to end: files in, signals and run log out (ADR-0022 §5).</summary>
[Trait("Category", "Integration")]
public sealed class DropFolderScanTests(PostgresFixture db) : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "partneros-inbox-" + Guid.NewGuid().ToString("N"));
    private readonly Guid workspace = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Files_are_stored_once_however_often_they_are_delivered_and_a_new_version_is_a_new_signal()
    {
        await using var services = Build();
        Put("msg-1", "v1");
        var first = await SourceScannerTests.ScanAsync(services, workspace, "email", lookBack: TimeSpan.FromMinutes(1));
        Assert.Equal((1, 1), (first.Fetched, first.New));
        Assert.Empty(Waiting());

        Put("msg-1", "v1");
        var again = await SourceScannerTests.ScanAsync(services, workspace, "email");
        Assert.Equal((1, 1, 0), (again.Fetched, again.Unchanged, again.New));
        Assert.Empty(Waiting());

        Put("msg-1", "v2");
        await SourceScannerTests.ScanAsync(services, workspace, "email");
        Assert.Equal(2L, await SignalCount());
    }

    [Fact]
    public async Task A_scan_that_fails_before_its_commit_leaves_every_file_where_it_was()
    {
        await using var services = Build(s => s.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(new BrokenEmbedding()));
        Put("msg-1", "v1");
        File.WriteAllText(Path.Combine(root, "email", "bad.json"), "[]");

        await Assert.ThrowsAnyAsync<Exception>(() => SourceScannerTests.ScanAsync(services, workspace, "email"));

        Assert.Equal(["bad.json", "msg-1_v1.json"], Waiting());
        Assert.Equal(0L, await SignalCount());
    }

    [Fact]
    public async Task The_run_log_counts_rejected_files_without_their_text_and_says_when_there_are_no_new_files()
    {
        await using var services = Build();
        Put("msg-1", "v1");
        Put("msg-2", "v1", item => item["confidential words"] = "x");

        var first = await EventsAsync(services);
        var second = await EventsAsync(services);

        Assert.Contains(first, e => e.StartsWith("Warn poll: 1 item(s)", StringComparison.Ordinal) && e.Contains("rejected=1", StringComparison.Ordinal));
        Assert.DoesNotContain(first, e => e.Contains("confidential", StringComparison.Ordinal));
        Assert.Contains("Info poll: no new files.", second);
        Assert.Equal(1L, await SignalCount());
    }

    [Fact]
    public async Task The_banner_warns_about_a_stopped_export_unless_its_source_is_off()
    {
        await using var services = Build();
        Assert.Equal("email", Assert.Single((await BannerAsync(services)).MissedExports).Source);

        await using var off = Build(s => s.AddScoped<IWorkspaceSettings, EmailOff>());
        Assert.Empty((await BannerAsync(off)).MissedExports);
    }

    private ServiceProvider Build(Action<IServiceCollection>? configure = null) => TestServices.BuildWithSources(
        db.ConnectionString, configure, new()
        {
            ["Intake:Sources:0:Kind"] = "drop-folder",
            ["Sources:Bridge:InboxPath"] = root,
        });

    private void Put(string id, string version, Action<JsonObject>? change = null)
    {
        var item = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Inbox, "samples", "email.json")))!.AsObject();
        (item["id"], item["version"]) = (id, version);
        change?.Invoke(item);
        Directory.CreateDirectory(Path.Combine(root, "email"));
        var path = Path.Combine(root, "email", $"{id}_{version}.json");
        File.WriteAllText(path, item.ToJsonString());
    }

    private string[] Waiting() => Directory.GetFiles(Path.Combine(root, "email"), "*.json")
        .Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();

    private async Task<object?> SignalCount() => await Db.ScalarAsync(
        db.ConnectionString, "SELECT count(*) FROM intake.signals WHERE workspace_id = @w AND origin = 'drop-folder'", ("w", workspace));

    private async Task<List<string>> EventsAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<IScanService>().RunAsync(new ScanNowRequest(workspace, ["email"]), Ct);
        var events = await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().RunEvents.Where(e => e.RunId == run.RunId).ToListAsync(Ct);
        return events.Select(e => $"{e.Level} {e.Message}").ToList();
    }

    private async Task<BannerView> BannerAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<RunReader>().BannerAsync(workspace, Ct);
    }

    private sealed class EmailOff : IWorkspaceSettings
    {
        public Task<GeneralSettings?> GeneralAsync(Guid workspaceId, CancellationToken cancellationToken) => Task.FromResult<GeneralSettings?>(null);

        public Task<IReadOnlySet<string>> TurnedOffSourcesAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "email" });
    }

    private sealed class BrokenEmbedding : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new TimeoutException("embedding failed");

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
