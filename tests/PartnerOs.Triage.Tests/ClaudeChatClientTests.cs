using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic;
using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Infrastructure;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests;

/// <summary>
/// The Claude adapter against a stub HTTP handler: what goes on the wire and how the answer is read back. No
/// request leaves the process and no real key is used.
/// </summary>
public sealed class ClaudeChatClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_request_carries_the_schema_the_effort_and_no_tools()
    {
        using var handler = new StubHandler(Answer(Valid(), "end_turn"));

        await Classify(handler);

        using var body = JsonDocument.Parse(handler.Body);
        var root = body.RootElement;
        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal("low", root.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("json_schema", root.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        Assert.False(root.TryGetProperty("tools", out _));
        Assert.Contains("untrusted data", root.GetProperty("system")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cache_tokens_are_counted_and_priced_separately()
    {
        using var handler = new StubHandler(Answer(Valid(), "end_turn", input: 100, cacheRead: 2000, output: 300));

        var result = await Classify(handler);

        var call = Assert.Single(result.Calls);
        Assert.Equal((2100L, 2000L, 300L), (call.InputTokens, call.CacheReadTokens, call.OutputTokens));
        Assert.Equal(((100 * 0.10m) + (2000 * 0.01m) + (300 * 0.50m)) / 1_000_000m, call.CostUsd);
    }

    [Fact]
    public async Task A_refusal_becomes_needs_human_with_its_category()
    {
        using var handler = new StubHandler(Answer("", "refusal", stopDetails: """{"type":"refusal","category":"cyber","explanation":"x"}"""));

        var result = await Classify(handler);

        Assert.Equal((ClassificationStatus.NeedsHuman, "refused:cyber"), (result.Status, result.NeedsHumanReason));
        Assert.Equal(1, handler.Requests);
    }

    private static async Task<ClassificationResult> Classify(StubHandler handler)
    {
        var options = new ClassifierOptions();
        var client = new AnthropicClient { ApiKey = "test-placeholder", HttpClient = new HttpClient(handler), MaxRetries = 0 };
        using var chat = new ClaudeChatClient(client.AsIChatClient(options.Model), options);
        return await Classifier(chat, options).ClassifyAsync(Request(), Ct);
    }

    private static string Answer(string text, string stopReason, int input = 1000, int cacheRead = 0, int output = 200, string stopDetails = "null") => $$$"""
        {"id":"msg_test","type":"message","role":"assistant","model":"claude-haiku-5-5",
         "content":[{"type":"text","text":{{{JsonSerializer.Serialize(text)}}}}],
         "stop_reason":"{{{stopReason}}}","stop_details":{{{stopDetails}}},"stop_sequence":null,
         "usage":{"input_tokens":{{{input}}},"output_tokens":{{{output}}},"cache_read_input_tokens":{{{cacheRead}}},"cache_creation_input_tokens":0}}
        """;

    private sealed class StubHandler(string response) : HttpMessageHandler
    {
        public string Body { get; private set; } = "";

        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
