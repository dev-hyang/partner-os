using PartnerOs.Triage.Classification;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests;

/// <summary>"Too little to triage" rules (PRD S1 US-2, CR-008). Cases mirror the golden set's short signals.</summary>
public sealed class InsufficientInfoRulesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClassificationRequest Signal(string source, string body, string title = "") =>
        new($"{source}:x1", source, "someone", title, body, []);

    [Theory]
    [InlineData("chat", "@jordan.lee can you look at this?", InsufficientInfoRules.TooShort)]
    [InlineData("mr", "this might break some merchants, thoughts?", InsufficientInfoRules.TooShort)]
    [InlineData("chat", "@jordan.lee https://status.example.net/incidents/8812", InsufficientInfoRules.LinkOnly)]
    [InlineData("chat", "@jordan.lee shipments API returning 500 for all EU merchants since 09:10", null)]
    [InlineData("chat", "@jordan.lee INT-111 needs your review before Friday", null)]
    [InlineData("mr", "@jordan.lee please review !482 today", null)]
    [InlineData("mr", "@jordan.lee please add a test for the 429 retry path", null)]
    [InlineData("tracker", "Confirmed: still failing.", null)]
    [InlineData("chat", "@jordan.lee 能否在商户每日发货导出里加上承运商名称？", null)]
    public void A_request_with_too_little_to_triage_is_flagged(string source, string body, string? expected)
    {
        Assert.Equal(expected, InsufficientInfoRules.Check(Signal(source, body), minWords: 8));
    }

    [Theory]
    [InlineData("Quick one", "Is this expected?", InsufficientInfoRules.TooShort)]
    [InlineData("FYI?", "https://docs.example.org/shared/q4-plan", InsufficientInfoRules.LinkOnly)]
    [InlineData("AWF carrier API key expires Friday, please rotate", "As per subject, thanks.", null)]
    public void An_email_counts_its_subject(string subject, string body, string? expected)
    {
        Assert.Equal(expected, InsufficientInfoRules.Check(Signal("email", body, subject), minWords: 8));
    }

    [Fact]
    public async Task A_short_request_needs_a_human_and_keeps_its_fields_even_when_the_model_is_confident()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid(o => o["confidence"] = 0.95)));

        var result = await Classifier(chat).ClassifyAsync(Request("Thoughts?") with { Title = "" }, Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, InsufficientInfoRules.TooShort), (result.Status, result.NeedsHumanReason));
        Assert.Equal(0.95, result.Classification!.Confidence);
        Assert.Equal(Reasons.InsufficientInfo, Reasons.Code(result.NeedsHumanReason!));
    }

    [Fact]
    public async Task A_short_signal_the_model_calls_noise_still_goes_to_a_human()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid(o =>
        {
            o["is_request"] = false;
            o["type"] = "noise";
            o["urgency"] = "none";
            o["service"] = "";
            o["summary"] = "";
            o["duplicate_of"] = "";
            o["related"] = Array.Empty<string>();
            o["dependencies"] = Array.Empty<object>();
        })));

        var result = await Classifier(chat).ClassifyAsync(Request("can you look at this?") with { Title = "" }, Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, InsufficientInfoRules.TooShort), (result.Status, result.NeedsHumanReason));
        Assert.False(result.Classification!.IsRequest);
    }
}
