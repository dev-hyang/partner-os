using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Infrastructure;

/// <summary>
/// The OpenAI-compatible adapter (ADR-0016, Proposed): any gateway that speaks <c>/v1/chat/completions</c>, through
/// the Microsoft.Extensions.AI OpenAI integration. The same prompt, JSON schema and validation as the Claude adapter;
/// no tools are ever sent. The key comes from <see cref="ApiKeySource"/>, never from a file in this repository.
/// Gateways differ in whether they honour <c>response_format</c> (some drop it silently), so the schema is also
/// written into the system prompt and a Markdown code fence around the answer is removed. The answer is still
/// validated in code like any other (ADR-0015 §4).
/// </summary>
internal sealed class OpenAiCompatibleChatClient(IChatClient inner, bool schemaInPrompt = true, double? temperature = null) : DelegatingChatClient(inner)
{
    public static OpenAiCompatibleChatClient Create(ClassifierOptions options, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"Ai:Endpoints:{options.EndpointName ?? "<endpoint>"}:BaseUrl must be an absolute https URL.");
        }

        var clientOptions = new OpenAIClientOptions { Endpoint = endpoint, RetryPolicy = new ClientRetryPolicy(maxRetries: 4) };
        if (http is not null)
        {
            clientOptions.Transport = new HttpClientPipelineTransport(http);
        }

        var chat = new ChatClient(options.Model, new ApiKeyCredential(ApiKeySource.Resolve(options)), clientOptions);
        return new OpenAiCompatibleChatClient(chat.AsIChatClient(), options.StructuredOutput != "native", options.Temperature);
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = options?.Clone() ?? new ChatOptions();
        request.Tools = null;
        request.ToolMode = null;
        request.Temperature ??= (float?)temperature;
        if (schemaInPrompt && request.ResponseFormat is ChatResponseFormatJson { Schema: { } schema })
        {
            request.Instructions += SchemaInstruction + schema.GetRawText();
        }

        var response = await base.GetResponseAsync(messages, request, cancellationToken).ConfigureAwait(false);
        if (response.RawRepresentation is ChatCompletion raw && !string.IsNullOrEmpty(raw.Refusal))
        {
            // The refusal text is model output about untrusted input: it is not stored, only the fact of a refusal.
            response.FinishReason = Microsoft.Extensions.AI.ChatFinishReason.ContentFilter;
            response.AdditionalProperties ??= [];
            response.AdditionalProperties[SignalClassifier.RefusalCategoryKey] = "model_refusal";
        }

        if (response.Text is { Length: > 0 } text && Unfence(text) is { } inner)
        {
            response.Messages = [new Microsoft.Extensions.AI.ChatMessage(ChatRole.Assistant, inner)];
        }

        return response;
    }

    internal const string SchemaInstruction =
        "\n\nReply with one JSON object only, with no prose and no code fence, that matches this JSON schema:\n";

    /// <returns>The text inside a single Markdown code fence, or null when the text is not fenced.</returns>
    internal static string? Unfence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal) || !trimmed.EndsWith("```", StringComparison.Ordinal) || trimmed.Length < 6)
        {
            return null;
        }

        var firstLineEnd = trimmed.IndexOf('\n', StringComparison.Ordinal);
        return firstLineEnd < 0 ? null : trimmed[(firstLineEnd + 1)..^3].Trim();
    }
}
