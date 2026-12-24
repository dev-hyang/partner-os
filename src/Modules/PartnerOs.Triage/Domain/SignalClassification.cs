namespace PartnerOs.Triage.Domain;

internal enum TriageStatus
{
    /// <summary>Waiting for classify: new, over the daily budget, or after a failed call.</summary>
    Pending,
    Classified,
    NeedsHuman,

    /// <summary>The signal could not be read (for example no longer kept); never sent to the model.</summary>
    Skipped,
}

/// <summary>
/// The classify outcome for one signal (PRD S1 §7 <c>Classification</c>, ADR-0017 §5). The row exists from the moment the
/// signal is queued, so a budget stop or a failed call never loses a signal. The signal id is a value from Intake.
/// </summary>
internal sealed class SignalClassification
{
    public const int MaxSummary = 280;
    public const int MaxReason = 100;
    public const int MaxRules = 160;

    private SignalClassification()
    {
    }

    public Guid SignalId { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public TriageStatus Status { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    public DateTimeOffset? ClassifiedAt { get; private set; }

    /// <summary>Failed calls so far; at the limit the signal goes to the queue as needs_human.</summary>
    public int Attempts { get; private set; }

    /// <summary>Exception type of the last failed call; never message text (ADR-0009 §6).</summary>
    public string? LastError { get; private set; }

    public string? Model { get; private set; }

    /// <summary>"&lt;source&gt;:&lt;sourceId&gt;" of the signal: an id, not text, for the queue's labels and filters.</summary>
    public string? SignalKey { get; private set; }

    public string? Source { get; private set; }

    /// <summary>When the source received the message, for the newest-first queue; null on rows from before CR-012.</summary>
    public DateTimeOffset? ReceivedAt { get; private set; }

    public string? PromptVersion { get; private set; }

    public bool? IsRequest { get; private set; }

    public string? Type { get; private set; }

    public string? Urgency { get; private set; }

    public string? Service { get; private set; }

    public string? Summary { get; private set; }

    public string? Injection { get; private set; }

    /// <summary>
    /// The ADR-0006 §3 rules that fired on the signal's text, comma-separated (InjectionRules); null when none did. Set
    /// whatever the model answers, so a flag holds even when the call fails or the model is fooled.
    /// </summary>
    public string? InjectionRules { get; private set; }

    /// <summary>Flagged for the reviewer: a rule fired, or the model's suspicion is medium or high (ADR-0006 §3).</summary>
    public bool InjectionFlagged => InjectionRules is not null || Injection is "medium" or "high";

    /// <summary>The model's own 0–1 confidence (US-2); below the threshold the signal needs a human.</summary>
    public double? Confidence { get; private set; }

    /// <summary>
    /// Credentials found in what this signal sent (ADR-0018 §4): they went out as [SECRET], and only their fingerprints
    /// are kept. Above 0 the reviewer sees that a credential was shared in a message.
    /// </summary>
    public int SecretsShared { get; private set; }

    /// <summary>The earlier signal the classifier judged to be the same need.</summary>
    public Guid? DuplicateOf { get; private set; }

    /// <summary>A classifier reason (insufficient_info:&lt;rule&gt;, low_confidence, validation_failed, refused:&lt;category&gt;), "error:&lt;type&gt;" or "signal_unavailable".</summary>
    public string? Reason { get; private set; }

    public long InputTokens { get; private set; }

    public long OutputTokens { get; private set; }

    /// <summary>Null when a model in the call has no configured price.</summary>
    public decimal? CostUsd { get; private set; }

    public static SignalClassification Queue(Guid workspaceId, Guid signalId, DateTimeOffset now) => new()
    {
        SignalId = signalId,
        WorkspaceId = workspaceId,
        Status = TriageStatus.Pending,
        QueuedAt = now,
        CostUsd = 0,
    };

    /// <summary>Records which signal this is, once Triage has read it (ADR-0019: the queue filters by source and sorts by time).</summary>
    public void Describe(string signalKey, string source, DateTimeOffset receivedAt)
    {
        SignalKey = signalKey.Length > 200 ? signalKey[..200] : signalKey;
        Source = source.Length > 20 ? source[..20] : source;
        ReceivedAt = receivedAt;
    }

    public void FlagSecrets(int count) => SecretsShared = Math.Max(SecretsShared, count);

    public void FlagInjection(IReadOnlyList<string> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var joined = rules.Count == 0 ? null : string.Join(",", rules);
        InjectionRules = joined is { Length: > MaxRules } ? joined[..MaxRules] : joined;
    }

    public void Classify(ClassifiedFields fields, CallTotals totals, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(fields);
        Complete(TriageStatus.Classified, totals, now);
        Apply(fields);
    }

    /// <param name="fields">A valid answer that still needs a human (low confidence): kept for the reviewer.</param>
    public void SendToHuman(string reason, CallTotals totals, DateTimeOffset now, ClassifiedFields? fields = null)
    {
        Complete(TriageStatus.NeedsHuman, totals, now);
        Reason = Clip(reason);
        if (fields is not null)
        {
            Apply(fields);
        }
    }

    private void Apply(ClassifiedFields fields)
    {
        IsRequest = fields.IsRequest;
        Type = fields.Type;
        Urgency = fields.Urgency;
        Service = fields.Service;
        Summary = fields.Summary.Length > MaxSummary ? fields.Summary[..MaxSummary] : fields.Summary;
        Injection = fields.Injection;
        DuplicateOf = fields.DuplicateOf;
        Confidence = fields.Confidence;
    }

    /// <summary>Records a failed call; returns true when the attempts are used up and the signal now needs a human.</summary>
    public bool Fail(string errorType, int maxAttempts, DateTimeOffset now)
    {
        Attempts++;
        LastError = Clip(errorType);
        if (Attempts < maxAttempts)
        {
            return false;
        }

        SendToHuman($"error:{errorType}", CallTotals.None, now);
        return true;
    }

    public void Skip(string reason, DateTimeOffset now)
    {
        Status = TriageStatus.Skipped;
        Reason = Clip(reason);
        ClassifiedAt = now;
    }

    private void Complete(TriageStatus status, CallTotals totals, DateTimeOffset now)
    {
        if (Status != TriageStatus.Pending)
        {
            throw new InvalidOperationException($"Signal {SignalId} is {Status}, not pending.");
        }

        Status = status;
        ClassifiedAt = now;
        Model = totals.Model;
        PromptVersion = totals.PromptVersion;
        InputTokens += totals.InputTokens;
        OutputTokens += totals.OutputTokens;
        CostUsd = CostUsd is null || totals.CostUsd is null ? null : CostUsd + totals.CostUsd;
    }

    private static string Clip(string value) => value.Length > MaxReason ? value[..MaxReason] : value;
}

/// <summary>The validated fields stored for a classified signal, as lower-case codes.</summary>
internal sealed record ClassifiedFields(
    bool IsRequest, string Type, string Urgency, string? Service, string Summary, string Injection, Guid? DuplicateOf,
    double? Confidence = null);

/// <summary>What the model calls for one signal cost.</summary>
internal sealed record CallTotals(string? Model, string? PromptVersion, long InputTokens, long OutputTokens, decimal? CostUsd)
{
    public static readonly CallTotals None = new(null, null, 0, 0, 0);

    public long Tokens => InputTokens + OutputTokens;
}
