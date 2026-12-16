using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;

namespace PartnerOs.IntegrationTests;

/// <summary>
/// The fake classifier's answers with one change: a fixed token count, a forced duplicate, or a set confidence. Used to
/// drive the scan's classify step into states the plain fake never reaches.
/// </summary>
internal sealed partial class FakeVariant(Action<JsonObject, string>? rewrite = null, int? tokens = null) : IChatClient
{
    private readonly FakeClassifierChatClient inner = new();

    public static FakeVariant Metered(int tokens) => new(tokens: tokens);

    public static FakeVariant WithConfidence(double confidence) => new((answer, _) => answer["confidence"] = confidence);

    /// <summary>Names the first candidate, of any kind, as the duplicate.</summary>
    public static FakeVariant NamingFirstCandidateAsDuplicate() => new((answer, user) =>
    {
        var first = FirstCandidate().Match(user);
        if (first.Success)
        {
            answer["duplicate_of"] = JsonNode.Parse($"\"{first.Groups[1].Value}\"")!.GetValue<string>();
        }
    });

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var response = await inner.GetResponseAsync(list, options, cancellationToken);
        var answer = JsonNode.Parse(response.Text)!.AsObject();
        rewrite?.Invoke(answer, list.Last(m => m.Role == ChatRole.User).Text);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer.ToJsonString()))
        {
            ModelId = response.ModelId,
            FinishReason = response.FinishReason,
            Usage = tokens is { } t ? new UsageDetails { InputTokenCount = t - 10, OutputTokenCount = 10 } : response.Usage,
        };
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() => inner.Dispose();

    [GeneratedRegex("<candidates>\\s*\\[\\s*\\{\\s*\"id\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex FirstCandidate();
}

/// <summary>The plain fake, slowed down and counted, so two overlapping triage passes can be observed.</summary>
internal sealed class CountingChatClient : IChatClient
{
    private readonly FakeClassifierChatClient inner = new();
    private int calls;

    public int Calls => Volatile.Read(ref calls);

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref calls);
        await Task.Delay(20, cancellationToken);
        return await inner.GetResponseAsync(messages, options, cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() => inner.Dispose();
}

/// <summary>A provider that is down: every call throws, as the HTTP client does after its own retries.</summary>
internal sealed class FailingChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new HttpRequestException("gateway unavailable");

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
