using Microsoft.Extensions.AI;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Redaction;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Classify and validate for one signal (PRD S1 §5.2 steps 4–5, ADR-0015). One schema-constrained call with no
/// tools; an output that fails validation or is cut off is retried once, then the signal goes to the queue as
/// needs_human. A refusal is never retried. Transport errors are left to the client's own retries and then
/// propagate, so the step fails cleanly for this signal.
/// </summary>
internal sealed class SignalClassifier(IChatClient chat, ClassifierPrompt prompt, ClassificationValidator validator, ClassifierOptions options)
{
    /// <summary>Set by the Claude adapter when the model stopped with a refusal.</summary>
    public const string RefusalCategoryKey = "refusal_category";

    public const string CacheReadKey = "cache_read_input_tokens";
    public const string CacheWriteKey = "cache_creation_input_tokens";

    private const int MaxAttempts = 2;

    private readonly SecondOpinion secondOpinion = new(chat, prompt, validator, options, response => Usage(response, options));

    /// <summary>The client calls go through, for the start-up check of ADR-0018 §1.</summary>
    public IChatClient Client => chat;

    public async Task<ClassificationResult> ClassifyAsync(ClassificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.classify");
        activity?.SetTag("gen_ai.operation.name", "chat");
        activity?.SetTag("partneros.prompt_version", ClassifierPrompt.Version);

        var redacting = chat.GetService<RedactingChatClient>();
        if (redacting is null)
        {
            return Finish(activity, await CallAsync(request, request, null, activity, cancellationToken).ConfigureAwait(false));
        }

        // ADR-0018: redact before anything is built; the map is saved even when the call is blocked or fails.
        var session = await redacting.Redactor.BeginAsync(request.WorkspaceId, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await RedactedCallAsync(redacting.Redactor, session, request, activity, cancellationToken).ConfigureAwait(false);
            return Finish(activity, result with { Redaction = Summary(session, activity) });
        }
        finally
        {
            await redacting.Redactor.CompleteAsync(session, request.SignalKey, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ClassificationResult> RedactedCallAsync(
        OutboundRedactor redactor, RedactionSession session, ClassificationRequest request, System.Diagnostics.Activity? activity, CancellationToken ct)
    {
        ClassificationRequest outbound;
        double codeShare;
        try
        {
            (outbound, codeShare) = RequestRedaction.Apply(session, request);
        }
#pragma warning disable CA1031 // Fail closed: any redactor fault means nothing is sent.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return NeedsHuman($"{Reasons.RedactionBlocked}:error", []);
        }

        if (codeShare > redactor.Options.CodeHeavyRatio)
        {
            return NeedsHuman(Reasons.CodeHeavy, []);
        }

        try
        {
            return await CallAsync(request, outbound, session, activity, ct).ConfigureAwait(false);
        }
        catch (RedactionBlockedException blocked)
        {
            return NeedsHuman($"{Reasons.RedactionBlocked}:{string.Join("+", blocked.Kinds)}", []);
        }
    }

    /// <param name="request">The original request: the rules and the validator read it.</param>
    /// <param name="outbound">What the model sees (redacted when a session is given).</param>
    private async Task<ClassificationResult> CallAsync(
        ClassificationRequest request, ClassificationRequest outbound, RedactionSession? session, System.Diagnostics.Activity? activity, CancellationToken cancellationToken)
    {
        var messages = new List<ChatMessage> { new(ChatRole.User, ClassifierPrompt.User(outbound)) };
        var calls = new List<CallUsage>();
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var response = await chat.GetResponseAsync(messages, ChatOptions(session), cancellationToken).ConfigureAwait(false);
            calls.Add(Usage(response));
            activity?.SetTag("gen_ai.response.model", response.ModelId);

            if (response.FinishReason == ChatFinishReason.ContentFilter)
            {
                var category = response.AdditionalProperties?.GetValueOrDefault(RefusalCategoryKey)?.ToString() ?? "unknown";
                return NeedsHuman($"{Reasons.Refused}:{category}", calls);
            }

            if (response.FinishReason == ChatFinishReason.Length)
            {
                continue;
            }

            var (value, errors) = validator.Validate(response.Text, request);
            if (value is not null)
            {
                activity?.SetTag("partneros.classification.confidence", value.Confidence);
                var routed = Route(request, value, calls);
                return await SecondOpinionAsync(routed, request, outbound, session, activity, cancellationToken).ConfigureAwait(false);
            }

            activity?.AddEvent(new("validation_failed", tags: new() { ["errors"] = string.Join(",", errors) }));
        }

        return NeedsHuman(Reasons.ValidationFailed, calls);
    }

    /// <summary>The CR-009 trial: a second call only for a classified signal that the selector picks.</summary>
    private async Task<ClassificationResult> SecondOpinionAsync(
        ClassificationResult routed, ClassificationRequest request, ClassificationRequest outbound, RedactionSession? session,
        System.Diagnostics.Activity? activity, CancellationToken ct)
    {
        if (!secondOpinion.Enabled || routed is not { Status: ClassificationStatus.Classified, Classification: { } first }
            || SecondOpinionSelector.Cue(request) is not { } cue)
        {
            return routed;
        }

        activity?.SetTag("partneros.second_opinion.cue", cue);
        var calls = routed.Calls.ToList();
        var disagreement = await secondOpinion.DisagreementAsync(request, outbound, first, session, calls, ct).ConfigureAwait(false);
        activity?.SetTag("partneros.second_opinion.agreed", disagreement is null);
        return disagreement is null
            ? routed with { Calls = calls, SecondOpinion = cue }
            : new ClassificationResult(ClassificationStatus.NeedsHuman, first, $"{Reasons.Disagreement}:{disagreement}", calls, ClassifierPrompt.Version)
            {
                SecondOpinion = cue,
            };
    }

    /// <summary>Counts per kind on the trace (ADR-0018 §8); never values.</summary>
    private static RedactionSummary Summary(RedactionSession session, System.Diagnostics.Activity? activity)
    {
        foreach (var (kind, count) in session.Counts)
        {
            activity?.SetTag($"partneros.redaction.{kind}", count);
        }

        return new RedactionSummary(new Dictionary<string, int>(session.Counts), session.Secrets.Count);
    }

    /// <summary>
    /// US-2 "unsure" for a valid answer (CR-008): a signal with too little to triage, or a confidence under this
    /// model's threshold. Either way the answer is kept for the reviewer but drives no urgency and no link.
    /// </summary>
    private ClassificationResult Route(ClassificationRequest request, Classification value, List<CallUsage> calls)
    {
        // The rules do not depend on the model (CR-008): a short request the model calls noise must still reach a human.
        var reason = InsufficientInfoRules.Check(request, options.InsufficientInfoMinWords);
        reason ??= value.Confidence < options.NeedsHumanBelow ? Reasons.LowConfidence : null;
        return reason is null
            ? new ClassificationResult(ClassificationStatus.Classified, value, null, calls, ClassifierPrompt.Version)
            : new ClassificationResult(ClassificationStatus.NeedsHuman, value, reason, calls, ClassifierPrompt.Version);
    }

    private ChatOptions ChatOptions(RedactionSession? session)
    {
        var chatOptions = new ChatOptions
        {
            ModelId = options.Model,
            Instructions = prompt.System,
            MaxOutputTokens = options.MaxOutputTokens,
            ResponseFormat = ChatResponseFormat.ForJsonSchema(ClassificationSchema.Element, ClassificationSchema.Name),
        };
        if (session is not null)
        {
            chatOptions.AdditionalProperties = new() { [RedactingChatClient.SessionKey] = session };
        }

        return chatOptions;
    }

    private CallUsage Usage(ChatResponse response) => Usage(response, options);

    private static CallUsage Usage(ChatResponse response, ClassifierOptions options)
    {
        var usage = response.Usage;
        var input = usage?.InputTokenCount ?? 0;
        var output = usage?.OutputTokenCount ?? 0;
        var cacheRead = usage?.AdditionalCounts?.GetValueOrDefault(CacheReadKey) ?? 0;
        var cacheWrite = usage?.AdditionalCounts?.GetValueOrDefault(CacheWriteKey) ?? 0;
        var model = response.ModelId ?? options.Model;
        var cost = options.Prices.TryGetValue(model, out var price) ? price.Cost(input, output, cacheRead, cacheWrite) : (decimal?)null;
        return new CallUsage(model, input, output, cacheRead, cacheWrite, cost);
    }

    private static ClassificationResult NeedsHuman(string reason, List<CallUsage> calls) =>
        new(ClassificationStatus.NeedsHuman, null, reason, calls, ClassifierPrompt.Version);

    private static ClassificationResult Finish(System.Diagnostics.Activity? activity, ClassificationResult result)
    {
        activity?.SetTag("partneros.classification.status", result.Status.ToString().ToLowerInvariant());
        activity?.SetTag("partneros.classification.reason", result.NeedsHumanReason);
        activity?.SetTag("gen_ai.usage.input_tokens", result.Calls.Sum(c => c.InputTokens));
        activity?.SetTag("gen_ai.usage.output_tokens", result.Calls.Sum(c => c.OutputTokens));
        activity?.SetTag("partneros.cost_usd", result.CostUsd?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return result;
    }
}
