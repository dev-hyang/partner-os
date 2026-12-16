using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Redaction;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests.Redaction;

/// <summary>ADR-0018 through the classifier: what reaches the provider client, and the fail-closed outcomes.</summary>
public sealed class RedactedClassificationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (SignalClassifier Classifier, ScriptedChatClient Provider, InMemoryRedactionMapStore Store) Build(
        RedactionOptions? options = null, params ChatResponse[] responses)
    {
        var provider = new ScriptedChatClient(responses.Length > 0 ? responses : [ScriptedChatClient.Text(Valid())]);
        var store = new InMemoryRedactionMapStore();
        var redactor = new OutboundRedactor(store, options ?? new RedactionOptions());
        return (Classifier(new RedactingChatClient(provider, redactor, "test")), provider, store);
    }

    private static string Sent(ScriptedChatClient provider) =>
        string.Join("\n", provider.Calls.SelectMany(c => c.Messages).Select(m => m.Text).Prepend(provider.Calls[0].Options?.Instructions ?? ""));

    [Fact]
    public async Task The_provider_sees_tokens_only_and_the_signal_and_excerpts_share_them()
    {
        var (classifier, provider, store) = Build();
        var body = "Dana here: call me at +1 555 010 2233 or dana@contoso.example.com. Cards like 4111 1111 1111 1111 fail.";
        var request = Request(body) with
        {
            Candidates = [Request().Candidates[0] with { Excerpt = "dana@contoso.example.com asked the same" }, Request().Candidates[1]],
        };

        var result = await classifier.ClassifyAsync(request, Ct);

        Assert.Equal(ClassificationStatus.Classified, result.Status);
        var sent = Sent(provider);
        Assert.DoesNotContain("contoso", sent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("555 010", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("4111", sent, StringComparison.Ordinal);
        Assert.Equal(2, sent.Split("[EMAIL_1]").Length - 1);
        Assert.Contains("[PERSON_1]", sent, StringComparison.Ordinal);
        Assert.Equal(2, result.Redaction!.Counts["email"]);
        Assert.Null(provider.Calls[0].Options?.AdditionalProperties?.GetValueOrDefault(RedactingChatClient.SessionKey));
        Assert.NotEmpty((await store.LoadAsync(Guid.Empty, Ct)));
    }

    [Fact]
    public async Task Shared_identifier_tokens_reach_the_model_verbatim_in_the_signal_and_the_evidence()
    {
        // ADR-0008 §2 through ADR-0018: the model must still see that both signals share one token. No detector
        // masks identifier shapes, so the token is identical on both sides; a mask would be consistent anyway,
        // because the signal and its candidates share one redaction session.
        var (classifier, provider, _) = Build();
        var request = Request("Labels fail with ERR_PARCEL_WEIGHT_UNIT; we also changed awf.poll.maxBatchSize and E40213.") with
        {
            Candidates =
            [
                Request().Candidates[0] with { Excerpt = "converter rejects grams: ERR_PARCEL_WEIGHT_UNIT", Evidence = "shares identifier ERR_PARCEL_WEIGHT_UNIT" },
                Request().Candidates[1] with { Excerpt = "set awf.poll.maxBatchSize to 500", Evidence = "shares identifier awf.poll.maxBatchSize" },
            ],
        };

        await classifier.ClassifyAsync(request, Ct);

        var sent = Sent(provider);
        Assert.Equal(3, sent.Split("ERR_PARCEL_WEIGHT_UNIT").Length - 1);
        Assert.Equal(3, sent.Split("awf.poll.maxBatchSize").Length - 1);
        Assert.Contains("E40213", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("[ID_", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_goes_out_as_SECRET_and_is_counted()
    {
        var (classifier, provider, store) = Build();

        var result = await classifier.ClassifyAsync(Request("Login fails with pass" + "word: Winter2026!x, please reset."), Ct);

        Assert.DoesNotContain("Winter2026", Sent(provider), StringComparison.Ordinal);
        Assert.Equal(1, result.Redaction!.Secrets);
        Assert.Equal("email:e01", Assert.Single(store.Secrets).SignalKey);
    }

    [Fact]
    public async Task A_mostly_code_signal_is_not_sent()
    {
        var (classifier, provider, _) = Build();
        var diff = "diff --git a/a.cs b/a.cs\n@@ -1,4 +1,4 @@\n" + string.Join("\n", Enumerable.Range(0, 20).Select(i => $"-var x{i} = {i};\n+var x{i} = {i + 1};"));

        var result = await classifier.ClassifyAsync(Request("Review this:\n" + diff), Ct);

        Assert.Equal((ClassificationStatus.NeedsHuman, "code_heavy"), (result.Status, result.NeedsHumanReason));
        Assert.Empty(provider.Calls);
    }

    [Fact]
    public async Task A_value_left_in_the_final_payload_blocks_the_call()
    {
        // A redactor that misses emails stands in for a detector gap: the rescan must still stop the call.
        var provider = new ScriptedChatClient(ScriptedChatClient.Text(Valid()));
        var redactor = new OutboundRedactor(new InMemoryRedactionMapStore(), new RedactionOptions());
        var client = new RedactingChatClient(provider, redactor, "test");
        var messages = new List<ChatMessage> { new(ChatRole.User, "plain") };
        var leaking = new ChatOptions { Instructions = "reply to ops@example.org", AdditionalProperties = new() { [RedactingChatClient.SessionKey] = await redactor.BeginAsync(Guid.Empty, Ct) } };

        var blocked = await Assert.ThrowsAsync<RedactionBlockedException>(() => client.GetResponseAsync(messages, leaking, Ct));

        Assert.Equal(["email"], blocked.Kinds);
        Assert.Empty(provider.Calls);
    }

    [Fact]
    public async Task A_caller_without_a_session_is_redacted_by_the_decorator()
    {
        var provider = new ScriptedChatClient(ScriptedChatClient.Text("ok"));
        var client = new RedactingChatClient(provider, new OutboundRedactor(new InMemoryRedactionMapStore(), new RedactionOptions()), "test");

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "write to ops@example.org")], null, Ct);

        Assert.Equal("write to [EMAIL_1]", Assert.Single(Assert.Single(provider.Calls).Messages).Text);
    }

    [Fact]
    public async Task Without_the_layer_nothing_is_redacted()
    {
        var provider = new ScriptedChatClient(ScriptedChatClient.Text(Valid()));

        var result = await Classifier(provider).ClassifyAsync(Request(), Ct);

        Assert.Null(result.Redaction);
        Assert.Contains("dana@contoso", Sent(provider), StringComparison.Ordinal);
    }
}
