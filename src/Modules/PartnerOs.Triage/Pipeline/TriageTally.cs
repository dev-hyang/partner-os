using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Pipeline;

/// <summary>Counts for one <see cref="SignalTriage"/> call; becomes the <see cref="TriageResult"/> the run log shows.</summary>
internal sealed class TriageTally(long usedToday)
{
    private readonly Dictionary<string, int> failures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> redacted = new(StringComparer.Ordinal);
    private decimal? cost = 0;

    public long UsedToday { get; private set; } = usedToday;

    public bool BudgetReached { get; set; }

    public int Sent { get; private set; }

    public int Classified { get; private set; }

    public int NeedsHuman { get; private set; }

    public int NotRequests { get; private set; }

    public int Opened { get; private set; }

    public int Linked { get; private set; }

    public long Tokens { get; private set; }

    /// <param name="redaction">What the redaction layer replaced (ADR-0018 §8): counts only, summed per kind.</param>
    public void Add(CallTotals totals, RedactionSummary? redaction = null)
    {
        ArgumentNullException.ThrowIfNull(totals);
        foreach (var (kind, count) in redaction?.Counts ?? new Dictionary<string, int>())
        {
            redacted[kind] = redacted.GetValueOrDefault(kind) + count;
        }

        Sent++;
        Tokens += totals.Tokens;
        UsedToday += totals.Tokens;
        cost = cost is null || totals.CostUsd is null ? null : cost + totals.CostUsd;
    }

    public void Fail(string errorType) => failures[errorType] = failures.GetValueOrDefault(errorType) + 1;

    public void Group(GroupOutcome outcome, bool needsHuman)
    {
        if (needsHuman)
        {
            NeedsHuman++;
        }
        else
        {
            Classified++;
        }

        switch (outcome)
        {
            case GroupOutcome.None:
                NotRequests++;
                break;
            case GroupOutcome.Opened:
                Opened++;
                break;
            case GroupOutcome.Linked:
                Linked++;
                break;
        }
    }

    /// <param name="pending">Signals of the workspace still pending after the call.</param>
    public TriageResult ToResult(int pending) => new(
        Sent, Classified, NeedsHuman, pending, BudgetReached, Tokens, cost ?? 0, Opened, Linked, NotRequests, failures, redacted);
}
