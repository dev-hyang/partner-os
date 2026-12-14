using System.Text.Json;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Fixtures;

namespace PartnerOs.Intake.Tests;

/// <summary>PRD S1 §5.2 step 2 and US-1: deterministic noise rules, tested on the golden fixtures.</summary>
public sealed class SignalFilterTests
{
    private static readonly string[] Self = ["jordan.lee", "jordan.lee@fabrikam.example.com"];
    private static readonly SignalFilter Filter = new(Self);

    [Fact]
    public async Task The_filter_drops_exactly_the_structurally_obvious_noise_in_the_golden_set()
    {
        var signals = await AllFixtureSignals();

        var dropped = signals
            .Select(s => (Key: Key(s), Result: Filter.Evaluate(s)))
            .Where(x => !x.Result.Keep)
            .ToDictionary(x => x.Key, x => x.Result.Rule);

        var expected = new Dictionary<string, string?>
        {
            ["chat:c02"] = SignalFilter.OwnMessage,
            ["email:e06"] = SignalFilter.AutoReply,
            ["email:e09"] = SignalFilter.BulkMail,
            ["email:e11"] = SignalFilter.AutoReply,
            ["mr:m01"] = SignalFilter.BotAuthor,
            ["mr:m02"] = SignalFilter.BotAuthor,
            ["mr:m10"] = SignalFilter.BotAuthor,
            ["tracker:t01"] = SignalFilter.BotAuthor,
            ["tracker:t18"] = SignalFilter.BotAuthor,
        };
        Assert.Equal(expected.OrderBy(p => p.Key), dropped.OrderBy(p => p.Key));
    }

    [Fact]
    public async Task No_gold_request_is_ever_dropped()
    {
        var requests = GoldRequests();
        var signals = await AllFixtureSignals();

        var droppedRequests = signals.Where(s => requests.Contains(Key(s)) && !Filter.Evaluate(s).Keep).Select(Key).ToList();

        Assert.Empty(droppedRequests);
    }

    [Fact]
    public void Text_in_the_body_cannot_make_a_signal_look_automated()
    {
        var signal = Signal(
            "email", "a.person@example.com",
            body: "Auto-Submitted: auto-replied\nList-Unsubscribe: yes\nThis is an automated message from noreply.",
            attributes: []);

        Assert.True(Filter.Evaluate(signal).Keep);
    }

    [Theory]
    [InlineData("Jordan Lee <jordan.lee@fabrikam.example.com>")]
    [InlineData("JORDAN.LEE")]
    public void Own_messages_match_by_handle_or_address_case_insensitively(string author)
    {
        Assert.Equal(SignalFilter.OwnMessage, Filter.Evaluate(Signal("chat", author)).Rule);
    }

    [Theory]
    [InlineData("header.Auto-Submitted", "auto-generated", SignalFilter.AutoReply)]
    [InlineData("header.Precedence", "bulk", SignalFilter.BulkMail)]
    [InlineData("header.List-Id", "<news.example.org>", SignalFilter.BulkMail)]
    public void Mail_headers_mark_automatic_mail(string header, string value, string rule)
    {
        var signal = Signal("email", "x@example.com", attributes: new() { [header] = value });

        Assert.Equal(rule, Filter.Evaluate(signal).Rule);
    }

    [Fact]
    public void Auto_submitted_no_is_a_human_message()
    {
        var signal = Signal("email", "x@example.com", attributes: new() { ["header.Auto-Submitted"] = "no" });

        Assert.True(Filter.Evaluate(signal).Keep);
    }

    [Fact]
    public void A_noreply_sender_is_dropped_only_for_email()
    {
        Assert.Equal(SignalFilter.NoReplySender, Filter.Evaluate(Signal("email", "no-reply@example.com")).Rule);
        Assert.True(Filter.Evaluate(Signal("chat", "noreply-fan")).Keep);
    }

    [Fact]
    public void A_kept_signal_has_no_rule_and_decision_keep()
    {
        var result = Filter.Evaluate(Signal("chat", "sam.ortiz"));

        Assert.Equal((true, null, FilterDecisions.Keep), (result.Keep, result.Rule, result.Decision));
    }

    internal static async Task<List<NormalizedSignal>> AllFixtureSignals()
    {
        var all = new List<NormalizedSignal>();
        foreach (var source in new[] { "email", "chat", "tracker", "mr" })
        {
            var page = await new FixtureSource(source, RepoPaths.SourceFile(source), new FakeClock(DateTimeOffset.UnixEpoch), 100)
                .PollAsync(null, TestContext.Current.CancellationToken);
            all.AddRange(page.Signals);
        }

        return all;
    }

    internal static HashSet<string> GoldRequests()
    {
        using var labels = JsonDocument.Parse(File.ReadAllText(RepoPaths.Labels));
        return labels.RootElement.GetProperty("labels").EnumerateArray()
            .Where(l => l.GetProperty("isRequest").GetBoolean())
            .Select(l => l.GetProperty("id").GetString()!)
            .ToHashSet();
    }

    internal static string Key(NormalizedSignal s) => $"{s.Provenance.Source}:{s.Provenance.SourceId}";

    internal static NormalizedSignal Signal(
        string source, string author, string body = "hello", Dictionary<string, string>? attributes = null, string title = "t")
    {
        var at = DateTimeOffset.UnixEpoch;
        var id = Guid.NewGuid().ToString("N");
        return new NormalizedSignal(
            new SourceProvenance(source, id, "1", new Uri($"fixture://{source}/{id}"), at, SignalOrigins.Fixture),
            author, at, title, body, attributes ?? []);
    }
}
