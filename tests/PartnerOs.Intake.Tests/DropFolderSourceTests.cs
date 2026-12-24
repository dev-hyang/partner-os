using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Inbox;

namespace PartnerOs.Intake.Tests;

/// <summary>The connector bridge's inbox on disk (ADR-0022 §5): nothing moves before the acknowledge step.</summary>
public sealed class DropFolderSourceTests : IDisposable
{
    private readonly InboxTestFolder inbox = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => inbox.Dispose();

    [Fact]
    public async Task Polling_maps_the_files_and_leaves_them_in_place()
    {
        inbox.PutEmail("a");
        inbox.Put("b.json", "{}");

        var delivery = await inbox.Source().ReceiveAsync(null, Ct);

        var signal = Assert.Single(delivery.Page.Signals);
        Assert.Equal(("a", "2026-12-14T09:05:00Z", "drop-folder"), (signal.Provenance.SourceId, signal.Provenance.Version, signal.Provenance.Origin));
        Assert.Equal("https://mail.example.com/messages/msg-1001", signal.Provenance.Url.AbsoluteUri);
        Assert.Equal("$.schemaVersion: is required", Assert.Single(delivery.Rejected).Reason);
        Assert.Equal(["a.json", "b.json"], inbox.Files());
    }

    [Fact]
    public async Task Acknowledging_deletes_ingested_files_and_sets_rejected_ones_aside_with_the_reason()
    {
        inbox.PutEmail("a");
        inbox.Put("b.json", "not json");
        var source = inbox.Source();

        var counts = source.Acknowledge(await source.ReceiveAsync(null, Ct));

        Assert.Equal((1, 0, 0), (counts[PollCodes.Rejected], counts[PollCodes.NotCleared], counts[PollCodes.NoNewFiles]));
        Assert.Equal([InboxFolder.MarkerName], inbox.Files());
        Assert.Equal(["b.json", "b.json.reason.txt"], inbox.Files("rejected"));
        Assert.Contains("not valid JSON", await File.ReadAllTextAsync(Path.Combine(inbox.Email, "rejected", "b.json.reason.txt"), Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kept_files_stay_in_processed_for_the_configured_days()
    {
        inbox.PutEmail("a");
        var source = inbox.Source(keepDays: 3);
        source.Acknowledge(await source.ReceiveAsync(null, Ct));
        Assert.Equal(["a.json"], inbox.Files("processed"));

        await ScanAt(InboxTestFolder.Now.AddDays(2));
        Assert.Equal(["a.json"], inbox.Files("processed"));

        await ScanAt(InboxTestFolder.Now.AddDays(3));
        Assert.Empty(inbox.Files("processed"));
    }

    [Fact]
    public async Task A_file_replaced_after_the_poll_is_not_cleared()
    {
        inbox.PutEmail("a");
        var source = inbox.Source();
        var delivery = await source.ReceiveAsync(null, Ct);
        inbox.PutEmail("a", writtenAt: InboxTestFolder.Now);

        Assert.Equal(1, source.Acknowledge(delivery)[PollCodes.NotCleared]);
        Assert.Contains("a.json", inbox.Files());
    }

    [Fact]
    public async Task A_half_written_new_file_waits_instead_of_being_rejected()
    {
        inbox.Put("a.json", "{ \"schemaVersion\": 1,", writtenAt: InboxTestFolder.Now.AddSeconds(-5));
        inbox.Put("b.json.tmp", "{");

        var delivery = await inbox.Source().ReceiveAsync(null, Ct);

        Assert.Equal((0, 1), (delivery.Rejected.Count, delivery.Busy));
    }

    [Fact]
    public async Task A_field_that_appears_twice_is_rejected()
    {
        inbox.Put("a.json", InboxTestFolder.Sample("email").ToJsonString().Replace("{\"schemaVersion\":1", "{\"schemaVersion\":1,\"id\":\"other\"", StringComparison.Ordinal));

        Assert.Single((await inbox.Source().ReceiveAsync(null, Ct)).Rejected);
    }

    [Fact]
    public async Task A_late_file_with_an_older_time_is_read_and_the_cursor_does_not_go_back()
    {
        inbox.PutEmail("late", item => item["receivedAt"] = "2026-12-01T08:00:00Z");
        const string Cursor = "2026-12-14T09:05:00.0000000+00:00";

        var delivery = await inbox.Source().ReceiveAsync(Cursor, Ct);

        Assert.Single(delivery.Page.Signals);
        Assert.Equal(Cursor, delivery.Page.NextCursor);
    }

    [Fact]
    public async Task An_empty_or_missing_folder_reports_no_new_files()
    {
        Directory.Delete(inbox.Email);
        var source = inbox.Source();

        Assert.Equal(1, source.Acknowledge(await source.ReceiveAsync(null, Ct))[PollCodes.NoNewFiles]);
    }

    private async Task ScanAt(DateTimeOffset now)
    {
        var source = inbox.Source(keepDays: 3, now);
        source.Acknowledge(await source.ReceiveAsync(null, Ct));
    }
}
