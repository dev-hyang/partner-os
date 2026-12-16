using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// The deterministic classifier that tests and CI use (ADR-0015 §1): no network, no key, the same answer every run.
/// It keeps every signal as a normal-urgency question, echoes the matcher's duplicate and related suggestions, and
/// never flags injection, so eval numbers with it measure the plumbing, not classification quality.
/// </summary>
internal sealed partial class FakeClassifierChatClient : IChatClient
{
    public const string ModelId = "fake-classifier-v1";

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var user = messages.Last(m => m.Role == ChatRole.User).Text;
        var candidates = ReadCandidates(user);
        var answer = new
        {
            is_request = true,
            type = "question",
            urgency = "normal",
            service = "",
            summary = Title(user),
            duplicate_of = candidates.FirstOrDefault(c => c.Kind == "duplicate").Id ?? "",
            related = candidates.Where(c => c.Kind == "related").Select(c => c.Id).Take(ClassificationValidator.MaxListItems),
            dependencies = Array.Empty<object>(),
            injection_suspicion = "none",
            confidence = 0.9,
        };
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(answer)))
        {
            ModelId = ModelId,
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 0, OutputTokenCount = 0 },
        };
        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The classifier does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }

    private static string Title(string user)
    {
        var match = TitlePattern().Match(user);
        var title = match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : string.Empty;
        title = title.Length == 0 ? "Untitled signal" : title;
        return title.Length > 200 ? title[..200] : title;
    }

    private static List<(string? Id, string Kind)> ReadCandidates(string user)
    {
        var match = CandidatesPattern().Match(user);
        if (!match.Success)
        {
            return [];
        }

        using var document = JsonDocument.Parse(match.Groups[1].Value);
        return document.RootElement.EnumerateArray()
            .Select(c => ((string?)c.GetProperty("id").GetString(), c.GetProperty("matcher").GetString() ?? ""))
            .ToList();
    }

    [GeneratedRegex(@"<title>(.*?)</title>", RegexOptions.Singleline)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"<candidates>\s*(\[.*?\])\s*</candidates>", RegexOptions.Singleline)]
    private static partial Regex CandidatesPattern();
}
