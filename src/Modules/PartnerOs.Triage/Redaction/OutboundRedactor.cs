namespace PartnerOs.Triage.Redaction;

/// <summary>Opens a redaction session on a workspace's map and saves what it added (ADR-0018 §2, §6).</summary>
internal sealed class OutboundRedactor(IRedactionMapStore store, RedactionOptions options)
{
    public RedactionOptions Options => options;

    public async Task<RedactionSession> BeginAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        new(workspaceId, await store.LoadAsync(workspaceId, cancellationToken).ConfigureAwait(false), options.Lists);

    /// <param name="signalKey">The signal the call was for; its credentials are fingerprinted under it.</param>
    public Task CompleteAsync(RedactionSession session, string? signalKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return store.SaveAsync(session.WorkspaceId, signalKey, session.Added, session.Secrets, cancellationToken);
    }
}

/// <summary>Nothing was sent: the payload still carried a value, or redaction itself failed (ADR-0018 §5).</summary>
internal sealed class RedactionBlockedException(IReadOnlyList<string> kinds)
    : Exception("Outbound payload blocked by redaction: " + string.Join(",", kinds))
{
    public IReadOnlyList<string> Kinds { get; } = kinds;
}
