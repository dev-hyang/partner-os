using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests;

/// <summary>The CR-009 trial of CR-008 option 4: selection before classification, and routing on disagreement.</summary>
public sealed class SecondOpinionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Two things. (1) rotate the secret today. (2) set up a sandbox next quarter.", "enumerated")]
    [InlineData("Is the export late? Or is it the timezone?", "questions")]
    [InlineData("这个 webhook 的 retry 好像有问题, can you check the logs", "script_mix")]
    [InlineData("The poller times out, and also can we rename the columns in the export", "several_asks")]
    [InlineData("Duplicate shipments since yesterday, or maybe it is our own sync job.", "hedged")]
    [InlineData("Please add a retry policy setting per merchant.", null)]
    public void Only_the_text_shape_selects_a_signal(string body, string? cue)
    {
        Assert.Equal(cue, SecondOpinionSelector.Cue(Request(body) with { Title = "Webhook retries" }));
    }

    private const string TwoAsks = "Two things. (1) rotate the secret today. (2) set up a sandbox next quarter.";

    [Fact]
    public async Task Off_makes_no_second_call()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat).ClassifyAsync(Request(TwoAsks), Ct);

        Assert.Equal((ClassificationStatus.Classified, 1, null), (result.Status, chat.Calls.Count, result.SecondOpinion));
    }

    [Fact]
    public async Task An_unselected_signal_makes_no_second_call()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()));

        await Classifier(chat, new ClassifierOptions { SecondOpinion = "resample" }).ClassifyAsync(Request(), Ct);

        Assert.Single(chat.Calls);
    }

    [Fact]
    public async Task A_resample_that_disagrees_routes_the_signal_and_keeps_the_first_answer()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()), ScriptedChatClient.Text(Valid(o => o["urgency"] = "low")));

        var result = await Classifier(chat, new ClassifierOptions { SecondOpinion = "resample" }).ClassifyAsync(Request(TwoAsks), Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, "disagreement:urgency", 2), (result.Status, result.NeedsHumanReason, result.Calls.Count));
        Assert.NotNull(result.Classification);
        Assert.Equal(1.0f, chat.Calls[1].Options!.Temperature);
    }

    [Fact]
    public async Task A_resample_that_agrees_keeps_the_classification_and_counts_the_call()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()), ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat, new ClassifierOptions { SecondOpinion = "resample" }).ClassifyAsync(Request(TwoAsks), Ct);

        Assert.Equal((ClassificationStatus.Classified, 2, "enumerated"), (result.Status, result.Calls.Count, result.SecondOpinion));
        Assert.Equal((2000, 400), (result.Calls.Sum(c => c.InputTokens), result.Calls.Sum(c => c.OutputTokens)));
    }

    [Theory]
    [InlineData("""{"one_clear_request":false,"why":"several_requests"}""", "disagreement:check_several_requests")]
    [InlineData("""{"one_clear_request":true,"why":"clear"}""", null)]
    [InlineData("not json", null)]
    public async Task The_check_routes_when_it_says_the_signal_is_not_one_clear_request(string answer, string? reason)
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()), ScriptedChatClient.Text(answer));

        var result = await Classifier(chat, new ClassifierOptions { SecondOpinion = "check" }).ClassifyAsync(Request(TwoAsks), Ct);

        Assert.Equal(reason, result.NeedsHumanReason);
        Assert.Equal(SecondOpinion.CheckInstructions, chat.Calls[1].Options!.Instructions);
        Assert.IsType<ChatResponseFormatJson>(chat.Calls[1].Options!.ResponseFormat);
    }
}
