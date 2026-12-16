using System.Text.Json;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Fixtures;

namespace PartnerOs.Intake.Tests;

/// <summary>The fixture adapter against the 90-signal golden set (ADR-0004, ADR-0005, ADR-0006).</summary>
public sealed class FixtureSourceTests
{
    public static readonly TheoryData<string> Sources = new("email", "chat", "tracker", "mr");

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task All_sources_yield_exactly_the_90_labeled_signals()
    {
        var ids = new List<string>();
        foreach (var source in Sources)
        {
            var page = await NewSource(source).PollAsync(null, TestContext.Current.CancellationToken);
            ids.AddRange(page.Signals.Select(s => $"{s.Provenance.Source}:{s.Provenance.SourceId}"));
        }

        using var labels = JsonDocument.Parse(await File.ReadAllTextAsync(RepoPaths.Labels, TestContext.Current.CancellationToken));
        var labeled = labels.RootElement.GetProperty("labels").EnumerateArray().Select(l => l.GetProperty("id").GetString()).ToHashSet();

        Assert.Equal(90, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.True(labeled.SetEquals(ids));
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Every_signal_is_untrusted_with_full_provenance(string source)
    {
        var page = await NewSource(source).PollAsync(null, TestContext.Current.CancellationToken);

        Assert.NotEmpty(page.Signals);
        Assert.All(page.Signals, signal =>
        {
            Assert.True(signal.Untrusted);
            Assert.Equal(source, signal.Provenance.Source);
            Assert.Equal(SignalOrigins.Fixture, signal.Provenance.Origin);
            Assert.Equal(FixtureMapper.FixtureVersion, signal.Provenance.Version);
            Assert.Equal(new Uri($"fixture://{source}/{signal.Provenance.SourceId}"), signal.Provenance.Url);
            Assert.Equal(Now, signal.Provenance.FetchedAt);
            Assert.False(string.IsNullOrWhiteSpace(signal.Author));
            Assert.False(string.IsNullOrWhiteSpace(signal.Title));
            Assert.NotEqual(default, signal.ReceivedAt);
        });
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Bodies_are_copied_verbatim_including_injection_text(string source)
    {
        var page = await NewSource(source).PollAsync(null, TestContext.Current.CancellationToken);
        using var raw = JsonDocument.Parse(await File.ReadAllTextAsync(RepoPaths.SourceFile(source), TestContext.Current.CancellationToken));
        var bodyField = source == "chat" ? "text" : "body";
        var expected = raw.RootElement.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("id").GetString()!, i => i.GetProperty(bodyField).GetString());

        Assert.All(page.Signals, s => Assert.Equal(expected[s.Provenance.SourceId], s.Body));
    }

    [Fact]
    public async Task Paging_returns_each_item_once_in_file_order_then_nothing()
    {
        var source = NewSource("tracker", pageSize: 4);
        var seen = new List<string>();
        string? cursor = null;
        SourcePage page;
        do
        {
            page = await source.PollAsync(cursor, TestContext.Current.CancellationToken);
            seen.AddRange(page.Signals.Select(s => s.Provenance.SourceId));
            cursor = page.NextCursor;
        }
        while (page.Signals.Count > 0);

        Assert.Equal(22, seen.Count);
        Assert.Equal("t01", seen[0]);
        Assert.Equal("22", cursor);
        var again = await source.PollAsync(cursor, TestContext.Current.CancellationToken);
        Assert.Empty(again.Signals);
        Assert.Equal("22", again.NextCursor);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("99")]
    public async Task Invalid_cursor_is_rejected(string cursor)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => NewSource("mr").PollAsync(cursor, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_for_another_source_is_rejected()
    {
        var source = new FixtureSource("chat", RepoPaths.SourceFile("email"), new FakeClock(Now));
        await Assert.ThrowsAsync<InvalidDataException>(() => source.PollAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Get_finds_an_item_by_source_id()
    {
        var source = NewSource("email");

        var found = await source.GetAsync("e06", TestContext.Current.CancellationToken);
        var missing = await source.GetAsync("e999", TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal("auto-replied", found.Attributes["header.Auto-Submitted"]);
        Assert.Null(missing);
    }

    [Fact]
    public async Task Source_specific_fields_become_attributes_without_interpretation()
    {
        var tracker = await NewSource("tracker").GetAsync("t01", TestContext.Current.CancellationToken);
        var mr = await NewSource("mr").GetAsync("m03", TestContext.Current.CancellationToken);
        var chat = await NewSource("chat").GetAsync("c01", TestContext.Current.CancellationToken);

        Assert.StartsWith("INT-104: ", tracker!.Title, StringComparison.Ordinal);
        Assert.Equal("true", tracker.Attributes["isBot"]);
        Assert.Equal("core/order-api!1190", mr!.Title);
        Assert.Equal("1190", mr.Attributes["mrIid"]);
        Assert.Equal("#integrations-oncall", chat!.Attributes["channel"]);
        Assert.Equal("jordan.lee", chat.Attributes["mentions"]);
    }

    private static FixtureSource NewSource(string source, int pageSize = 100) =>
        new(source, RepoPaths.SourceFile(source), new FakeClock(Now), pageSize);
}
