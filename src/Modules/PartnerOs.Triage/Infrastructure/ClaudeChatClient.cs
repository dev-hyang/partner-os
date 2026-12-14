using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;
using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Infrastructure;

/// <summary>
/// The Claude adapter (ADR-0015 §2): the official SDK's <see cref="IChatClient"/>, which maps
/// <c>ChatOptions.ResponseFormat</c> to <c>output_config.format</c> (week 3 spike), wrapped to add what that mapping
/// leaves out: the explicit effort level, exact cache token counts, and the refusal category from
/// <c>stop_details</c>. No tools are ever sent. Credentials come from the SDK's own resolution
/// (<c>ant auth login</c> profile or <c>ANTHROPIC_API_KEY</c>), never from configuration files.
/// </summary>
internal sealed class ClaudeChatClient(IChatClient inner, ClassifierOptions settings) : DelegatingChatClient(inner)
{
    public static ClaudeChatClient Create(ClassifierOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var client = new AnthropicClient();
        return new ClaudeChatClient(client.AsIChatClient(options.Model), options);
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = options?.Clone() ?? new ChatOptions();
        request.Tools = null;
        request.RawRepresentationFactory = _ => new MessageCreateParams
        {
            Model = request.ModelId ?? settings.Model,
            MaxTokens = request.MaxOutputTokens ?? settings.MaxOutputTokens,
            Messages = [],
            OutputConfig = new OutputConfig { Effort = ParseEffort(settings.Effort) },
        };

        var response = await base.GetResponseAsync(messages, request, cancellationToken).ConfigureAwait(false);
        if (response.RawRepresentation is Message raw)
        {
            Annotate(response, raw);
        }

        return response;
    }

    private static void Annotate(ChatResponse response, Message raw)
    {
        var cacheRead = raw.Usage.CacheReadInputTokens ?? 0;
        var cacheWrite = raw.Usage.CacheCreationInputTokens ?? 0;
        response.ModelId = raw.Model;
        response.Usage = new UsageDetails
        {
            InputTokenCount = raw.Usage.InputTokens + cacheRead + cacheWrite,
            OutputTokenCount = raw.Usage.OutputTokens,
            AdditionalCounts = new()
            {
                [SignalClassifier.CacheReadKey] = cacheRead,
                [SignalClassifier.CacheWriteKey] = cacheWrite,
            },
        };

        if (raw.StopReason == "refusal")
        {
            response.FinishReason = ChatFinishReason.ContentFilter;
            response.AdditionalProperties ??= [];
            response.AdditionalProperties[SignalClassifier.RefusalCategoryKey] = raw.StopDetails?.Category?.ToString()?.Trim('"') ?? "unknown";
        }
    }

    private static Effort ParseEffort(string value) => value.ToUpperInvariant() switch
    {
        "LOW" => Effort.Low,
        "MEDIUM" => Effort.Medium,
        "HIGH" => Effort.High,
        "XHIGH" => Effort.Xhigh,
        "MAX" => Effort.Max,
        _ => throw new InvalidOperationException($"Unknown classifier effort '{value}'; use low, medium, high, xhigh or max."),
    };
}
