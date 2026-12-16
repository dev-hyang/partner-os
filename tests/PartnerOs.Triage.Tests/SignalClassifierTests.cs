using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests;

/// <summary>Classify and validate (PRD S1 §5.2 steps 4–5, ADR-0015 §4–§7).</summary>
public sealed class SignalClassifierTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_valid_answer_is_one_call_with_a_schema_and_no_tools()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Equal(ClassificationStatus.Classified, result.Status);
        var options = Assert.Single(chat.Calls).Options!;
        var format = Assert.IsType<ChatResponseFormatJson>(options.ResponseFormat);
        Assert.Equal(ClassificationSchema.Name, format.SchemaName);
        Assert.Null(options.Tools);
        Assert.Equal(("claude-haiku-5-5", ClassifierPrompt.Version), (options.ModelId, result.PromptVersion));
    }

    [Theory]
    [InlineData(0.59, 0.6, true)]
    [InlineData(0.6, 0.6, false)]
    [InlineData(0.75, 0.8, true)]
    public async Task A_valid_answer_below_the_confidence_threshold_needs_a_human_and_is_not_retried(
        double confidence, double threshold, bool needsHuman)
    {
        var expected = needsHuman ? ClassificationStatus.NeedsHuman : ClassificationStatus.Classified;
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid(o => o["confidence"] = confidence)));

        var result = await Classifier(chat, new ClassifierOptions { NeedsHumanBelow = threshold }).ClassifyAsync(Request(), Ct);

        Assert.Equal(expected, result.Status);
        Assert.Single(chat.Calls);
        Assert.Equal(confidence, result.Classification!.Confidence);
        Assert.Equal(expected == ClassificationStatus.NeedsHuman ? "low_confidence" : null, result.NeedsHumanReason);
    }

    [Fact]
    public async Task An_invalid_answer_is_retried_once()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid(o => o["service"] = "payments-core")), ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Equal((ClassificationStatus.Classified, 2), (result.Status, result.Calls.Count));
    }

    [Fact]
    public async Task Two_invalid_answers_go_to_the_queue_as_needs_human()
    {
        var bad = ScriptedChatClient.Text("not json");
        var chat = new ScriptedChatClient(bad, bad, bad);

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, "validation_failed", 2), (result.Status, result.NeedsHumanReason, chat.Calls.Count));
        Assert.Null(result.Classification);
    }

    [Fact]
    public async Task A_refusal_is_needs_human_with_its_category_and_is_never_retried()
    {
        var refusal = ScriptedChatClient.Text("", ChatFinishReason.ContentFilter);
        refusal.AdditionalProperties = new() { [SignalClassifier.RefusalCategoryKey] = "cyber" };
        var chat = new ScriptedChatClient(refusal, ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, "refused:cyber"), (result.Status, result.NeedsHumanReason));
        Assert.Single(chat.Calls);
    }

    [Fact]
    public async Task A_cut_off_answer_is_retried_then_reported_as_truncated()
    {
        var cut = ScriptedChatClient.Text("{\"is_request\": tr", ChatFinishReason.Length);
        var chat = new ScriptedChatClient(cut, cut);

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, "validation_failed", 2), (result.Status, result.NeedsHumanReason, chat.Calls.Count));
    }

    [Fact]
    public async Task Cost_adds_up_every_call_at_the_configured_price()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text("not json"), ScriptedChatClient.Text(Valid()));

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        // 2 calls × (1000 input × $0.10 + 200 output × $0.50) per million tokens.
        Assert.Equal(2 * ((1000 * 0.10m) + (200 * 0.50m)) / 1_000_000m, result.CostUsd);
    }

    [Fact]
    public async Task A_model_without_a_price_records_a_null_cost()
    {
        var chat = new ScriptedChatClient(ScriptedChatClient.Text(Valid(), model: "some-other-model"));

        var result = await Classifier(chat).ClassifyAsync(Request(), Ct);

        Assert.Null(result.CostUsd);
    }

    [Fact]
    public async Task The_fake_echoes_the_matcher_and_passes_validation()
    {
        using var fake = new FakeClassifierChatClient();

        var result = await Classifier(fake).ClassifyAsync(Request(), Ct);

        Assert.Equal(ClassificationStatus.Classified, result.Status);
        Assert.Equal(("chat:c03", "Webhook retries per merchant"), (result.Classification!.DuplicateOf, result.Classification.Summary));
        Assert.Equal(0m, result.CostUsd ?? 0m);
    }
}
