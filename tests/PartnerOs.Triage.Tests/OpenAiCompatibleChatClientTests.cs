using System.Net;
using System.Text;
using System.Text.Json;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Infrastructure;
using static PartnerOs.Triage.Tests.ClassifierTestData;

namespace PartnerOs.Triage.Tests;

/// <summary>
/// The OpenAI-compatible adapter (ADR-0016) against a stub HTTP handler, and the key source. No request leaves the
/// process; the only key used is a placeholder written to a temporary file.
/// </summary>
public sealed class OpenAiCompatibleChatClientTests : IDisposable
{
    private const string Field = "settings.model.apiKey";
    private readonly string _keyFile = Path.Combine(Path.GetTempPath(), $"partneros-key-{Guid.NewGuid():N}.json");

    public OpenAiCompatibleChatClientTests() =>
        File.WriteAllText(_keyFile, """{"settings":{"model":{"apiKey":"test-placeholder","other":1}}}""");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => File.Delete(_keyFile);

    [Fact]
    public async Task The_request_carries_the_model_the_schema_the_system_prompt_and_no_tools()
    {
        using var handler = new StubHandler(Completion(Valid()));

        var result = await Classify(handler);

        Assert.Equal(ClassificationStatus.Classified, result.Status);
        Assert.Equal("https://gateway.example/v1/chat/completions", handler.Uri);
        Assert.Equal("Bearer test-placeholder", handler.Authorization);
        using var body = JsonDocument.Parse(handler.Body);
        var root = body.RootElement;
        Assert.Equal("test-model", root.GetProperty("model").GetString());
        Assert.Equal("json_schema", root.GetProperty("response_format").GetProperty("type").GetString());
        Assert.False(root.TryGetProperty("tools", out _));
        var first = root.GetProperty("messages")[0];
        Assert.Equal("system", first.GetProperty("role").GetString());
        Assert.Contains("untrusted data", first.GetProperty("content").ToString(), StringComparison.Ordinal);
        Assert.Contains("matches this JSON schema", first.GetProperty("content").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_model_marked_native_gets_the_schema_only_as_response_format()
    {
        using var handler = new StubHandler(Completion(Valid()));
        var options = Options();
        options.StructuredOutput = "native";
        using var http = new HttpClient(handler);
        using var chat = OpenAiCompatibleChatClient.Create(options, http);

        await Classifier(chat, options).ClassifyAsync(Request(), Ct);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("json_schema", body.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        Assert.DoesNotContain("matches this JSON schema", body.RootElement.GetProperty("messages")[0].ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(null, false)]
    public async Task Temperature_is_sent_only_when_the_catalog_sets_one(double? temperature, bool sent)
    {
        using var handler = new StubHandler(Completion(Valid()));
        var options = Options();
        options.Temperature = temperature;
        using var http = new HttpClient(handler);
        using var chat = OpenAiCompatibleChatClient.Create(options, http);

        await Classifier(chat, options).ClassifyAsync(Request(), Ct);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal(sent, body.RootElement.TryGetProperty("temperature", out var value));
        Assert.True(!sent || value.GetDouble() == 0.0);
    }

    [Fact]
    public async Task An_answer_in_a_code_fence_is_unwrapped_before_validation()
    {
        using var handler = new StubHandler(Completion("```json\n" + Valid() + "\n```"));

        var result = await Classify(handler);

        Assert.Equal(ClassificationStatus.Classified, result.Status);
        Assert.Null(OpenAiCompatibleChatClient.Unfence("{\"a\":1}"));
    }

    [Fact]
    public async Task Tokens_are_recorded_and_an_unpriced_model_has_no_cost()
    {
        using var handler = new StubHandler(Completion(Valid()));

        var call = Assert.Single((await Classify(handler)).Calls);

        Assert.Equal((1000L, 200L, "test-model"), (call.InputTokens, call.OutputTokens, call.Model));
        Assert.Null(call.CostUsd);
    }

    [Fact]
    public async Task A_refusal_becomes_needs_human_without_a_retry()
    {
        using var handler = new StubHandler(Completion(null, refusal: "I can't help with that."));

        var result = await Classify(handler);

        Assert.Equal((ClassificationStatus.NeedsHuman, "refusal:model_refusal"), (result.Status, result.NeedsHumanReason));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public void The_key_is_read_from_the_named_field_and_errors_never_show_a_value()
    {
        Assert.Equal("test-placeholder", ApiKeySource.FromFile(_keyFile, Field));

        var missing = Assert.Throws<InvalidOperationException>(() => ApiKeySource.FromFile(_keyFile, "settings.model.nope"));
        var notString = Assert.Throws<InvalidOperationException>(() => ApiKeySource.FromFile(_keyFile, "settings.model.other"));
        Assert.DoesNotContain("test-placeholder", missing.Message + notString.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_an_https_base_url_is_accepted()
    {
        var options = Options();
        options.BaseUrl = "http://gateway.example/v1";

        Assert.Throws<InvalidOperationException>(() => OpenAiCompatibleChatClient.Create(options));
    }

    private ClassifierOptions Options() => new()
    {
        Provider = "openai-compatible",
        Model = "test-model",
        BaseUrl = "https://gateway.example/v1",
        ApiKeyFile = _keyFile,
        ApiKeyField = Field,
    };

    private async Task<ClassificationResult> Classify(StubHandler handler)
    {
        var options = Options();
        using var http = new HttpClient(handler);
        using var chat = OpenAiCompatibleChatClient.Create(options, http);
        return await Classifier(chat, options).ClassifyAsync(Request(), Ct);
    }

    private static string Completion(string? content, string? refusal = null) => $$$"""
        {"id":"chatcmpl-test","object":"chat.completion","created":1765000000,"model":"test-model",
         "choices":[{"index":0,"finish_reason":"stop",
           "message":{"role":"assistant","content":{{{JsonSerializer.Serialize(content)}}},"refusal":{{{JsonSerializer.Serialize(refusal)}}}}}],
         "usage":{"prompt_tokens":1000,"completion_tokens":200,"total_tokens":1200}}
        """;

    private sealed class StubHandler(string response) : HttpMessageHandler
    {
        public string Body { get; private set; } = "";

        public string Uri { get; private set; } = "";

        public string Authorization { get; private set; } = "";

        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Uri = request.RequestUri!.ToString();
            Authorization = request.Headers.Authorization?.ToString() ?? "";
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
