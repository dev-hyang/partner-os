using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Tests.Redaction;

/// <summary>ADR-0018 §7, ADR-0019 condition 3: model output is shown with values, but secrets and code never come back.</summary>
public sealed class ReidentifierTests
{
    private static readonly Reidentifier Map = new(
    [
        new RedactionEntry("PERSON_1", RedactionKind.Person, "sam.ortiz"),
        new RedactionEntry("CUSTOMER_2", RedactionKind.Customer, "Northwind Traders"),
        new RedactionEntry("URL_1", RedactionKind.Url, "https://tracker.example/INT-102"),
    ]);

    [Theory]
    [InlineData("[PERSON_1] asks for [CUSTOMER_2] export", "sam.ortiz asks for Northwind Traders export")]
    [InlineData("raise [CUSTOMER_2].poll.maxBatchSize", "raise Northwind Traders.poll.maxBatchSize")]
    [InlineData("see [URL_1: INT-102]", "see https://tracker.example/INT-102")]
    [InlineData("rotate [SECRET] from [CODE: csharp, 12 lines]", "rotate [SECRET] from [CODE: csharp, 12 lines]")]
    [InlineData("[PERSON_9] is unknown", "[PERSON_9] is unknown")]
    public void Restores_mapped_tokens_only(string stored, string shown)
    {
        Assert.Equal(shown, Map.Restore(stored));
    }

    [Fact]
    public void Null_and_empty_pass_through()
    {
        Assert.Null(Map.Restore(null));
        Assert.Equal("", Map.Restore(""));
    }
}
