using System.Text.Json;
using System.Text.Json.Nodes;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Inbox;
using PartnerOs.Intake.Mapping;
using PartnerOs.Intake.Matching;

namespace PartnerOs.Intake.Tests;

/// <summary>The published inbox contract (docs/inbox): schemas, samples and the code that reads both agree (ADR-0022).</summary>
public sealed class InboxContractTests
{
    public static TheoryData<string> SourceNames => ["email", "chat", "tracker", "mr"];

    [Theory]
    [MemberData(nameof(SourceNames))]
    public void Every_sample_is_valid_and_carries_what_the_pipeline_needs(string source)
    {
        var item = Element(InboxTestFolder.Sample(source));
        Assert.Null(InboxSchema.For(source).FindProblem(item));

        var provenance = new SourceProvenance(source, "id", "v", new Uri("https://example.com"), DateTimeOffset.UnixEpoch, SignalOrigins.DropFolder);
        var signal = SourceItemMapper.Map(source, item, provenance);

        Assert.All([signal.Author, signal.Title, signal.Body], text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.Equal(TimeSpan.Zero, signal.ReceivedAt.Offset);
        Assert.Contains(source switch { "tracker" => "issueKey", "mr" => "mrIid", _ => "threadId" }, signal.Attributes.Keys);
    }

    [Theory]
    [MemberData(nameof(SourceNames))]
    public void Every_required_field_is_enforced(string source)
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Inbox, "schemas", $"{source}.schema.json")))!;
        foreach (var name in schema["required"]!.AsArray().Select(n => n!.GetValue<string>()))
        {
            var item = InboxTestFolder.Sample(source);
            item.Remove(name);
            Assert.Equal($"$.{name}: is required", InboxSchema.For(source).FindProblem(Element(item)));
        }
    }

    [Theory]
    [InlineData("schemaVersion", "2", "must be 1")]
    [InlineData("source", "\"chat\"", "must be 'email'")]
    [InlineData("id", "\"\"", "must not be empty")]
    [InlineData("version", "\"12345678901234567890123456789012345678901\"", "longer than 40")]
    [InlineData("url", "\"javascript:alert(1)\"", "http or https")]
    [InlineData("receivedAt", "\"2026-12-14 09:05\"", "RFC 3339")]
    [InlineData("receivedAt", "\"2026-12-14T09:05:00\"", "RFC 3339")]
    [InlineData("receivedAt", "\"2026-13-40T09:05:00Z\"", "RFC 3339")]
    [InlineData("body", "null", "must be text")]
    [InlineData("body", "\"a\\u0000b\"", "NUL")]
    [InlineData("to", "\"someone\"", "must be an array")]
    [InlineData("to", "[1]", "must be text")]
    [InlineData("headers", "{\"Received\":\"x\"}", "does not know")]
    [InlineData("summary", "\"added by the export\"", "does not know")]
    public void An_invalid_field_is_named_without_its_value(string field, string json, string expected)
    {
        var item = InboxTestFolder.Sample("email");
        item[field] = JsonNode.Parse(json);

        Assert.Contains(expected, InboxSchema.For("email").FindProblem(Element(item)), StringComparison.Ordinal);
    }

    [Fact]
    public void Half_a_surrogate_pair_is_a_problem_not_a_crash()
    {
        var text = InboxTestFolder.Sample("email").ToJsonString().Replace("conv-77", "\\ud800", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);

        Assert.Equal("$.threadId: must be text", InboxSchema.For("email").FindProblem(document.RootElement));
    }

    [Fact]
    public void A_source_without_a_schema_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => InboxSchema.For("pager"));

    private static JsonElement Element(JsonObject item) => JsonSerializer.SerializeToElement(item);
}
