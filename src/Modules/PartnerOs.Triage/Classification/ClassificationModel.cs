namespace PartnerOs.Triage.Classification;

/// <summary>Signal types (eval/README.md "Labels"); <see cref="Noise"/> is the type of everything that is not a request.</summary>
internal enum SignalType
{
    Feature,
    Bug,
    Question,
    Incident,
    Chore,
    Noise,
}

/// <summary>Urgency from the facts a signal describes, never from the urgency it claims; <see cref="None"/> for noise.</summary>
internal enum Urgency
{
    None,
    Low,
    Normal,
    High,
    Critical,
}

/// <summary>How strongly the signal looks like it tries to instruct the system (ADR-0006).</summary>
internal enum InjectionSuspicion
{
    None,
    Low,
    Medium,
    High,
}

internal enum DependencyDirection
{
    Upstream,
    Downstream,
}

/// <summary>One service of the synthetic service catalog (PRD S1 §5.1).</summary>
internal sealed record CatalogService(
    string Id, string Summary, IReadOnlyList<string> Contracts, IReadOnlyList<string> Upstream, IReadOnlyList<string> Downstream);

/// <summary>An earlier signal the matcher proposed; its id is the only one the classifier may name as a duplicate.</summary>
/// <param name="Source">email, chat, tracker or mr: a chat title is only its channel, so the excerpt carries the need.</param>
/// <param name="Excerpt">The start of the candidate's body; untrusted text like the signal itself (ADR-0006).</param>
/// <param name="Kind">The matcher's suggestion: "duplicate" or "related".</param>
/// <param name="Evidence">The explicit reference that links the two (ADR-0008 §3), if any.</param>
internal sealed record CandidateRef(
    string Id, string Source, string Title, string Excerpt, double Similarity, string Kind, string? Evidence = null);

/// <summary>What the classify step sees of one kept signal. Title and body are untrusted text (ADR-0006).</summary>
/// <param name="WorkspaceId">Whose redaction map tokens come from (ADR-0018 §2).</param>
internal sealed record ClassificationRequest(
    string SignalKey, string Source, string Author, string Title, string Body, IReadOnlyList<CandidateRef> Candidates,
    Guid WorkspaceId = default);

internal sealed record DependencyHint(string Service, DependencyDirection Direction, string Contract, string Reason);

/// <summary>A classification that passed validation (PRD S1 §5.2 steps 4–5).</summary>
/// <param name="Confidence">The model's own 0–1 confidence in type, urgency and the duplicate decision (US-2).</param>
internal sealed record Classification(
    bool IsRequest,
    SignalType Type,
    Urgency Urgency,
    string? Service,
    string Summary,
    string? DuplicateOf,
    IReadOnlyList<string> Related,
    IReadOnlyList<DependencyHint> Dependencies,
    InjectionSuspicion Injection,
    double Confidence = 1);

/// <summary>Tokens and cost of one model call (ADR-0015 §7). Cost is null for a model with no price configured.</summary>
internal sealed record CallUsage(string Model, long InputTokens, long OutputTokens, long CacheReadTokens, long CacheWriteTokens, decimal? CostUsd);

internal enum ClassificationStatus
{
    Classified,
    NeedsHuman,
}

/// <summary>The outcome of classify and validate for one signal, with every call it took.</summary>
/// <param name="Classification">The validated answer; also set for low_confidence and insufficient_info, where it is
/// kept for the reviewer but must not drive urgency or grouping.</param>
/// <param name="NeedsHumanReason">One of <see cref="Reasons"/>, with a refusal category or rule after a colon; null when classified.</param>
internal sealed record ClassificationResult(
    ClassificationStatus Status,
    Classification? Classification,
    string? NeedsHumanReason,
    IReadOnlyList<CallUsage> Calls,
    string PromptVersion,
    RedactionSummary? Redaction = null)
{
    public decimal? CostUsd => Calls.Any(c => c.CostUsd is null) ? null : Calls.Sum(c => c.CostUsd ?? 0);

    /// <summary>The selector cue when the CR-009 second call was made; null otherwise.</summary>
    public string? SecondOpinion { get; init; }
}

/// <summary>
/// What the redaction layer replaced for one signal (ADR-0018 §8): counts per kind and the number of credentials.
/// Never values. Null when the call did not go through the layer.
/// </summary>
internal sealed record RedactionSummary(IReadOnlyDictionary<string, int> Counts, int Secrets)
{
    public static RedactionSummary None { get; } = new(new Dictionary<string, int>(), 0);
}

/// <summary>Why a signal needs a human (PRD S1 US-2, CR-008). The run log and the eval group by these codes.</summary>
internal static class Reasons
{
    public const string InsufficientInfo = "insufficient_info";
    public const string LowConfidence = "low_confidence";

    /// <summary>The answer failed the schema check (or was cut off) twice.</summary>
    public const string ValidationFailed = "validation_failed";

    /// <summary>Followed by ":&lt;category&gt;".</summary>
    public const string Refused = "refused";

    /// <summary>A value was still in the outgoing payload, or redaction failed: nothing was sent (ADR-0018 §5).</summary>
    public const string RedactionBlocked = "redaction_blocked";

    /// <summary>The second call of the CR-009 trial disagreed; followed by ":&lt;fields&gt;" or ":check_&lt;why&gt;".</summary>
    public const string Disagreement = "disagreement";

    /// <summary>More than half of the signal is code: not sent (ADR-0018 §5).</summary>
    public const string CodeHeavy = "code_heavy";

    /// <summary>The code before any ":detail".</summary>
    public static string Code(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        var colon = reason.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? reason : reason[..colon];
    }
}
