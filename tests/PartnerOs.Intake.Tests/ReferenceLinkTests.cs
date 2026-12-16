using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Pipeline;

namespace PartnerOs.Intake.Tests;

/// <summary>Deterministic links from explicit references (ADR-0008 §3): no model decides these.</summary>
public sealed class ReferenceLinkTests
{
    private static readonly MatchingOptions Options = new() { DuplicateThreshold = 0.9, RelatedThreshold = 0.5, TopK = 2 };

    [Fact]
    public void A_ticket_owns_its_key_and_its_text_mentions_other_keys()
    {
        var refs = SignalReferences.Of(Tracker("t1", "INT-114", "Different from INT-102 (that one is about the status filter). See INT-114."));

        Assert.Equal(["key:INT-114"], refs.Own);
        Assert.Equal(["key:INT-102"], refs.Mentions);
    }

    [Fact]
    public void A_merge_request_owns_project_and_number_and_bang_numbers_stay_in_its_project()
    {
        var refs = SignalReferences.Of(MergeRequest("m1", "core/order-api", 1190, "please review !482 for BILL-301; a/b!7 is not a mention"));

        Assert.Equal(["mr:core/order-api!1190"], refs.Own);
        Assert.Equal(["key:BILL-301", "mr:core/order-api!482"], refs.Mentions.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Mail_and_chat_own_their_thread_and_lowercase_or_unnumbered_words_are_not_keys()
    {
        var refs = SignalReferences.Of(Mail("e1", "th-7", "re: sla-2 and HMAC-SHA256 signing, error 429"));

        Assert.Equal(["thread:email:th-7"], refs.Own);
        Assert.Empty(refs.Mentions);
    }

    [Theory]
    [InlineData("same thread", "th-1", "th-1", "Duplicate", "same thread:email:th-1", true)]
    [InlineData("mention of the other's own key", "INT-102", "key:INT-102", "Related", "references key:INT-102", true)]
    [InlineData("both mention a third key", "INV-1", "INV-1", "Related", "both reference key:INV-1", false)]
    public void Shared_references_link_with_evidence(string scenario, string a, string b, string kind, string evidence, bool overrides)
    {
        var (incoming, earlier) = scenario switch
        {
            "same thread" => (Refs(own: "thread:email:" + a), Refs(own: "thread:email:" + b)),
            "mention of the other's own key" => (Refs(mention: "key:" + a), Refs(own: b)),
            _ => (Refs(mention: "key:" + a), Refs(mention: "key:" + b)),
        };

        var link = SignalReferences.Link(incoming, earlier);

        Assert.Equal(new ReferenceLink(Enum.Parse<MatchKind>(kind), evidence, overrides), link);
        Assert.Null(SignalReferences.Link(Refs(own: "key:A-1"), Refs(own: "key:B-2")));
    }

    [Fact]
    public void A_reference_link_beats_similarity_in_both_directions_and_always_makes_the_list()
    {
        var matcher = new SimilarityMatcher(Options);
        float[] query = [1f, 0f];
        IndexedVector[] candidates =
        [
            new(Guid.NewGuid(), "named", [1f, 0f], Refs(own: "key:BILL-301")),       // cosine 1.0, but query names it: related
            new(Guid.NewGuid(), "thread", [0f, 1f], Refs(own: "thread:chat:t-1")),  // cosine 0.0, same thread: duplicate
            new(Guid.NewGuid(), "shared", [0.95f, 0.31f], Refs(mention: "key:INV-9")), // cosine ~0.95: shared mention keeps duplicate
            new(Guid.NewGuid(), "similar", [0.8f, 0.6f]),                            // similarity only, cut by TopK
        ];

        var matches = matcher.FindMatches(query, Refs(own: "thread:chat:t-1", mention: "key:BILL-301", also: "key:INV-9"), candidates);

        Assert.Equal(["named", "shared", "thread"], matches.Select(m => m.Key));
        Assert.Equal([MatchKind.Related, MatchKind.Duplicate, MatchKind.Duplicate], matches.Select(m => m.Kind));
        Assert.All(matches, m => Assert.NotNull(m.Evidence));
    }

    [Fact]
    public async Task In_a_batch_a_merge_request_naming_a_ticket_links_to_it_as_related_even_with_identical_text()
    {
        var processor = new SignalBatchProcessor(new SignalFilter(["me"]), new HashingEmbeddingGenerator(), new SimilarityMatcher(new MatchingOptions()));
        var text = "Invoice totals are off by one cent for multi-parcel shipments";
        var items = new (Guid, NormalizedSignal)[]
        {
            (Guid.NewGuid(), Tracker("t09", "BILL-301", text)),
            (Guid.NewGuid(), MergeRequest("m12", "finance/billing-service", 305, text + " (BILL-301)")),
        };

        var batch = await processor.ProcessAsync(items, new InMemoryCandidateIndex(), TestContext.Current.CancellationToken);

        var match = Assert.Single(batch.Signals[1].Matches);
        Assert.Equal((MatchKind.Related, "references key:BILL-301"), (match.Kind, match.Evidence));
        Assert.False(batch.Signals[1].IsDuplicate);
    }

    private static ReferenceSet Refs(string? own = null, string? mention = null, string? also = null) =>
        new(own is null ? [] : [own], new[] { mention, also }.OfType<string>().ToList());

    private static NormalizedSignal Tracker(string id, string key, string body) =>
        Build("tracker", id, $"{key}: summary", body, new() { ["issueKey"] = key });

    private static NormalizedSignal MergeRequest(string id, string project, int iid, string body) =>
        Build("mr", id, $"{project}!{iid}", body, new() { ["project"] = project, ["mrIid"] = iid.ToString(System.Globalization.CultureInfo.InvariantCulture) });

    private static NormalizedSignal Mail(string id, string thread, string body) =>
        Build("email", id, "subject", body, new() { ["threadId"] = thread });

    private static NormalizedSignal Build(string source, string id, string title, string body, Dictionary<string, string> attributes)
    {
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var provenance = new SourceProvenance(source, id, "1", new Uri($"fixture://{source}/{id}"), at, SignalOrigins.Fixture);
        return new NormalizedSignal(provenance, "pat@example.com", at, title, body, attributes);
    }
}
