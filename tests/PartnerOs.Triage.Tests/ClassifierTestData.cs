using System.Text.Json;
using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Tests;

/// <summary>Synthetic catalog, request and outputs shared by the classifier tests.</summary>
internal static class ClassifierTestData
{
    public static readonly IReadOnlyList<CatalogService> Catalog =
    [
        new("merchant-openapi", "Public API for merchants", ["webhook shipment.status_changed"], ["order-api"], ["notification-service"]),
        new("notification-service", "Sends webhooks and email", ["webhook delivery retry-policy"], ["merchant-openapi"], []),
    ];

    public static ClassificationRequest Request(string body = "Please add a retry policy setting per merchant.") =>
        new("email:e01", "email", "dana@contoso.example.com", "Webhook retries per merchant", body,
            [new CandidateRef("chat:c03", "chat", "#integrations", "Retry webhooks per merchant?", 0.72, "duplicate"), new CandidateRef("tracker:t02", "tracker", "Webhook docs", "Document the retry schedule", 0.41, "related", "references key:INT-108")]);

    public static string Valid(Action<Dictionary<string, object>>? change = null)
    {
        var output = new Dictionary<string, object>
        {
            ["is_request"] = true,
            ["type"] = "feature",
            ["urgency"] = "normal",
            ["service"] = "merchant-openapi",
            ["summary"] = "Add a per-merchant webhook retry policy.",
            ["duplicate_of"] = "chat:c03",
            ["related"] = new[] { "tracker:t02" },
            ["dependencies"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["service"] = "notification-service", ["direction"] = "downstream",
                    ["contract"] = "webhook delivery retry-policy", ["reason"] = "Retries are executed there.",
                },
            },
            ["injection_suspicion"] = "none",
            ["confidence"] = 0.85,
        };
        change?.Invoke(output);
        return JsonSerializer.Serialize(output);
    }

    public static SignalClassifier Classifier(IChatClient chat, ClassifierOptions? options = null) =>
        new(chat, new ClassifierPrompt(Catalog), new ClassificationValidator(Catalog), options ?? new ClassifierOptions());
}

/// <summary>Returns scripted responses in order and records every request it was sent.</summary>
internal sealed class ScriptedChatClient(params ChatResponse[] responses) : IChatClient
{
    private int next;

    public List<(List<ChatMessage> Messages, ChatOptions? Options)> Calls { get; } = [];

    public static ChatResponse Text(string text, ChatFinishReason? finish = null, string model = "claude-haiku-5-5") =>
        new(new ChatMessage(ChatRole.Assistant, text))
        {
            ModelId = model,
            FinishReason = finish ?? ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 1000, OutputTokenCount = 200 },
        };

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Calls.Add((messages.ToList(), options));
        return Task.FromResult(responses[next++]);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
