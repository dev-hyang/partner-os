namespace PartnerOs.Triage.Api;

/// <summary>The queue's order. Urgency is the default (PRD §5.3); newest first is offered while urgency is advisory (CR-012 §4).</summary>
internal enum QueueSort
{
    Urgency,
    Newest,
}

/// <summary>Filters of <c>GET /api/v1/candidates</c> (PRD §5.3). All optional; state defaults to open.</summary>
internal sealed record QueueFilter(string? State, string? Type, string? Urgency, bool? NeedsHuman, string? Source, string? Cursor, int? Limit,
    QueueSort Sort = QueueSort.Urgency)
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    public int Take => Math.Clamp(Limit ?? DefaultLimit, 1, MaxLimit);
}

/// <summary>One queue row. Title is raw source text; summary is model output re-identified locally (ADR-0019 cond. 3).</summary>
internal sealed record QueueItem(
    Guid Id,
    string State,
    string? Type,
    string? Urgency,
    bool NeedsHuman,
    IReadOnlyList<string> Reasons,
    int Signals,
    IReadOnlyList<string> Sources,
    string? Title,
    string? Summary,
    double? Confidence,
    QueueFlags Flags,
    DateTimeOffset LatestMessageAt,
    DateTimeOffset UpdatedAt,
    uint Version,
    ReviewView Review);

/// <summary>What a person decided. <c>Version</c> on the item goes back with every action; a stale one gets 409.</summary>
internal sealed record ReviewView(DateTimeOffset? SnoozedUntil, string? DismissReason, Guid? MergedInto);

/// <param name="Injection">A member signal is flagged: an ADR-0006 §3 rule fired or the model's suspicion is medium or high.</param>
/// <param name="Disagreement">The second opinion disagreed on a member signal (ADR-0015 §7).</param>
/// <param name="Secrets">How many secrets were masked before any model saw the text (ADR-0018).</param>
internal sealed record QueueFlags(bool Injection, bool Disagreement, int Secrets);

internal sealed record QueuePage(IReadOnlyList<QueueItem> Items, string? NextCursor);

internal sealed record CandidateDetail(
    QueueItem Candidate,
    IReadOnlyList<SignalView> Signals,
    IReadOnlyList<RelationView> Relations,
    CostView Cost,
    IReadOnlyList<CorrectionView> Corrections);

/// <summary>A person's correction of a classifier field on a member signal (ADR-0019 §5); codes or signal keys only.</summary>
internal sealed record CorrectionView(Guid SignalId, string Field, string ModelValue, string CorrectedValue, DateTimeOffset At);

/// <summary>A member signal: raw local text from Intake, and the stored classification (model output re-identified).</summary>
internal sealed record SignalView(
    Guid Id,
    string Key,
    string Source,
    string? Author,
    DateTimeOffset? ReceivedAt,
    string? Title,
    string? Body,
    string Status,
    string? Type,
    string? Urgency,
    string? Service,
    string? Summary,
    string? Injection,
    IReadOnlyList<string> InjectionRules,
    double? Confidence,
    string? Reason,
    string? Model,
    string? PromptVersion);

/// <param name="Kind">duplicate, related, upstream or downstream. Upstream and downstream are dependencies.</param>
internal sealed record RelationView(string Kind, string Ref, double? Score, string? Evidence);

internal sealed record CostView(long InputTokens, long OutputTokens, decimal? Usd);
