using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// The outbound boundary of ADR-0018: every chat call to a model off the device goes through here. A caller that knows
/// its structure (the classifier) redacts its fields first with <see cref="Redactor"/> and passes the session in
/// <see cref="SessionKey"/>; any other caller's user text is redacted here. Either way the final payload is rescanned
/// and nothing is sent if a value is left (fail closed).
/// </summary>
internal sealed class RedactingChatClient(IChatClient inner, OutboundRedactor redactor, string endpointName) : DelegatingChatClient(inner)
{
    /// <summary>ChatOptions.AdditionalProperties key: the <see cref="RedactionSession"/> the caller already applied.</summary>
    public const string SessionKey = "partneros.redaction.session";

    /// <summary>ChatOptions.AdditionalProperties key: the workspace whose map a caller without a session uses.</summary>
    public const string WorkspaceKey = "partneros.redaction.workspace";

    public OutboundRedactor Redactor => redactor;

    public string EndpointName => endpointName;

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var list = messages.ToList();
        var session = options?.AdditionalProperties?.GetValueOrDefault(SessionKey) as RedactionSession;
        var own = session is null;
        if (own)
        {
            var workspace = options?.AdditionalProperties?.GetValueOrDefault(WorkspaceKey) is Guid id ? id : Guid.Empty;
            session = await redactor.BeginAsync(workspace, cancellationToken).ConfigureAwait(false);
            list = list.Select(m => m.Role == ChatRole.User ? new ChatMessage(m.Role, session.Redact(m.Text).Text) : m).ToList();
        }

        Check(list, options);
        var response = await base.GetResponseAsync(list, Strip(options), cancellationToken).ConfigureAwait(false);
        if (own)
        {
            await redactor.CompleteAsync(session!, null, cancellationToken).ConfigureAwait(false);
        }

        return response;
    }

    /// <summary>Streaming is not used by any caller; refusing it keeps the boundary in one place.</summary>
    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming is not supported through the redaction layer.");

    /// <summary>Rescans everything that would be sent: the instructions and every message.</summary>
    private static void Check(List<ChatMessage> messages, ChatOptions? options)
    {
        var payload = string.Join("\n", messages.Select(m => m.Text).Prepend(options?.Instructions ?? ""));
        var found = LeakScanner.Find(payload);
        if (found.Count > 0)
        {
            Activity.Current?.SetTag("partneros.redaction.blocked", string.Join(",", found));
            throw new RedactionBlockedException(found);
        }
    }

    /// <summary>The session object never goes to the provider client.</summary>
    private static ChatOptions? Strip(ChatOptions? options)
    {
        if (options?.AdditionalProperties is not { } properties
            || !(properties.ContainsKey(SessionKey) || properties.ContainsKey(WorkspaceKey)))
        {
            return options;
        }

        var copy = options.Clone();
        copy.AdditionalProperties = new AdditionalPropertiesDictionary(
            properties.Where(p => p.Key is not SessionKey and not WorkspaceKey));
        return copy;
    }
}
