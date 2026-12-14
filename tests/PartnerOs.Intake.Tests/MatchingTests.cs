using Microsoft.Extensions.AI;
using PartnerOs.Intake.Filtering;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Pipeline;

namespace PartnerOs.Intake.Tests;

/// <summary>The embed-and-match step with the deterministic fake (ADR-0008 stays open).</summary>
public sealed class MatchingTests
{
    private static readonly HashingEmbeddingGenerator Embedder = new();

    [Fact]
    public async Task The_fake_embedding_is_deterministic_normalized_and_tagged_with_its_model()
    {
        var first = await Embedder.GenerateAsync(["Webhook retries fail for merchant 42"], cancellationToken: TestContext.Current.CancellationToken);
        var second = await Embedder.GenerateAsync(["Webhook retries fail for merchant 42"], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(first[0].Vector.ToArray(), second[0].Vector.ToArray());
        Assert.Equal(HashingEmbeddingGenerator.Dimensions, first[0].Vector.Length);
        Assert.Equal(1.0, Math.Sqrt(first[0].Vector.ToArray().Sum(v => (double)v * v)), 4);
        Assert.Equal(HashingEmbeddingGenerator.ModelId, first[0].ModelId);
        Assert.Equal(HashingEmbeddingGenerator.ModelId, Embedder.GetService<EmbeddingGeneratorMetadata>()?.DefaultModelId);
    }

    [Fact]
    public void Similar_text_scores_higher_than_unrelated_text()
    {
        var a = HashingEmbeddingGenerator.Embed("Please add a configurable webhook retry policy per merchant");
        var b = HashingEmbeddingGenerator.Embed("Can we get a configurable webhook retry policy for each merchant?");
        var c = HashingEmbeddingGenerator.Embed("Quarterly access review of the carrier gateway database");

        Assert.True(SimilarityMatcher.Cosine(a, b) > SimilarityMatcher.Cosine(a, c) + 0.3);
    }

    [Fact]
    public void Empty_text_and_mismatched_dimensions_score_zero()
    {
        Assert.Equal(0, SimilarityMatcher.Cosine(HashingEmbeddingGenerator.Embed(""), HashingEmbeddingGenerator.Embed("x y z")));
        Assert.Equal(0, SimilarityMatcher.Cosine([1f, 0f], [1f, 0f, 0f]));
    }

    [Fact]
    public void Matches_are_thresholded_ordered_and_capped()
    {
        var matcher = new SimilarityMatcher(new MatchingOptions { DuplicateThreshold = 0.9, RelatedThreshold = 0.5, TopK = 2 });
        float[] query = [1f, 0f];
        IndexedVector[] index =
        [
            new(Guid.NewGuid(), "a", [1f, 0f]),            // 1.0  duplicate
            new(Guid.NewGuid(), "b", [0.8f, 0.6f]),        // 0.8  related
            new(Guid.NewGuid(), "c", [0.6f, 0.8f]),        // 0.6  related, cut by TopK
            new(Guid.NewGuid(), "d", [0f, 1f]),            // 0.0  below the line
        ];

        var matches = matcher.FindMatches(query, index);

        Assert.Equal(["a", "b"], matches.Select(m => m.Key));
        Assert.Equal([MatchKind.Duplicate, MatchKind.Related], matches.Select(m => m.Kind));
    }

    [Fact]
    public async Task Dropped_signals_are_not_embedded_and_kept_ones_match_earlier_ones_in_the_batch()
    {
        var processor = new SignalBatchProcessor(
            new SignalFilter(["me"]), Embedder, new SimilarityMatcher(new MatchingOptions()));
        var text = "Merchant 42 asks for a configurable webhook retry policy before the January launch";
        var items = new[]
        {
            (Guid.NewGuid(), SignalFilterTests.Signal("email", "pat@example.com", body: text)),
            (Guid.NewGuid(), SignalFilterTests.Signal("chat", "pat", body: text)),
            (Guid.NewGuid(), SignalFilterTests.Signal("chat", "me", body: text)),
        };
        var index = new InMemoryCandidateIndex();

        var batch = await processor.ProcessAsync(items, index, TestContext.Current.CancellationToken);

        Assert.Null(batch.Signals[2].Vector);
        Assert.Equal(SignalFilter.OwnMessage, batch.Signals[2].Filter.Rule);
        Assert.Empty(batch.Signals[0].Matches);
        Assert.True(batch.Signals[1].IsDuplicate);
        Assert.Equal(2, index.Vectors.Count);
        Assert.Equal(HashingEmbeddingGenerator.ModelId, batch.EmbeddingModel);
        Assert.Equal(1, batch.FilterReport().Breakdown[SignalFilter.OwnMessage]);
        Assert.Equal((2, 1), (batch.EmbedReport().Items, batch.EmbedReport().Breakdown["duplicates"]));
    }
}
