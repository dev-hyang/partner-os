using PartnerOs.Intake.Matching;

namespace PartnerOs.Intake.Tests;

/// <summary>The add-only lexical channel of ADR-0008 §2: exact identifier tokens, after the semantic candidates.</summary>
public sealed class IdentifierChannelTests
{
    [Theory]
    [InlineData("Labels fail with ERR_PARCEL_WEIGHT_UNIT since the morning", "ERR_PARCEL_WEIGHT_UNIT")]
    [InlineData("We raised awf.poll.maxBatchSize to 500 in prod", "awf.poll.maxBatchSize")]
    [InlineData("see charts/order-api/values-prod.yaml for the override", "charts/order-api/values-prod.yaml")]
    [InlineData("the carrier answers E40213 for every retry", "E40213")]
    [InlineData("rename carrier_id in the export", "carrier_id")]
    public void Identifier_like_tokens_are_extracted(string text, string token)
    {
        Assert.Equal([token], IdentifierTokens.Extract(text));
    }

    [Theory]
    [InlineData("Please fix the export again, the order-api retry is slow and follow-up is needed.")]
    [InlineData("Mail ops@example.com or open https://tracker.example/browse/INT-125?x=a.b.c today")]
    [InlineData("INT-125 and BILL-301 are tracked; error 429 and version 2.14.0; api.contoso.com is down")]
    [InlineData("Version v2 of the API, HTTP 500, ISO 8601, a b_c")]
    public void Plain_words_numbers_hosts_urls_mails_and_issue_keys_are_not_identifiers(string text)
    {
        Assert.Empty(IdentifierTokens.Extract(text));
    }

    [Fact]
    public void Tokens_compare_case_insensitively_and_keep_the_incoming_spelling()
    {
        var incoming = new ReferenceSet([], [], ["AWF.Poll.MaxBatchSize"]);
        var earlier = new ReferenceSet([], [], ["awf.poll.maxbatchsize"]);

        Assert.Equal("AWF.Poll.MaxBatchSize", SignalReferences.SharedIdentifier(incoming, earlier));
        Assert.Null(SignalReferences.SharedIdentifier(incoming, ReferenceSet.None));
    }

    [Fact]
    public void Identifier_matches_are_appended_after_the_semantic_list_capped_and_never_reorder_it()
    {
        var matcher = new SimilarityMatcher(new MatchingOptions { DuplicateThreshold = 0.9, RelatedThreshold = 0.5, TopK = 2, IdentifierMatches = 2 });
        var code = new ReferenceSet([], [], ["ERR_X_Y"]);
        IndexedVector[] candidates =
        [
            new(Guid.NewGuid(), "near", [1f, 0f]),
            new(Guid.NewGuid(), "near-shares", [0.9f, 0.44f], code),
            new(Guid.NewGuid(), "third", [0.8f, 0.6f]),
            new(Guid.NewGuid(), "far-a", [0f, 1f], code),
            new(Guid.NewGuid(), "far-b", [0.1f, 1f], code),
            new(Guid.NewGuid(), "far-c", [0.2f, 1f], code),
        ];

        var matches = matcher.FindMatches([1f, 0f], new ReferenceSet([], [], ["err_x_y"]), candidates);

        Assert.Equal(["near", "near-shares", "far-c", "far-b"], matches.Select(m => m.Key));
        Assert.Equal([null, "shares identifier err_x_y", "shares identifier err_x_y", "shares identifier err_x_y"], matches.Select(m => m.Evidence));
        Assert.All(matches.Skip(2), m => Assert.Equal(MatchKind.Related, m.Kind));
    }

    [Fact]
    public void Without_identifiers_the_semantic_list_is_unchanged()
    {
        var matcher = new SimilarityMatcher(new MatchingOptions { RelatedThreshold = 0.5, TopK = 1 });
        IndexedVector[] candidates = [new(Guid.NewGuid(), "a", [1f, 0f]), new(Guid.NewGuid(), "b", [0f, 1f], new ReferenceSet([], [], ["ERR_X_Y"]))];

        Assert.Equal(["a"], matcher.FindMatches([1f, 0f], ReferenceSet.None, candidates).Select(m => m.Key));
    }
}
