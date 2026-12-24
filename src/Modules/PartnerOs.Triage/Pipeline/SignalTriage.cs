using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;
using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;
using PartnerOs.Triage.Domain;
using PartnerOs.Triage.Persistence;

namespace PartnerOs.Triage.Pipeline;

/// <summary>
/// Classify, validate and group for a run's new signals (ADR-0017 §5–§7). Every id is queued as pending first; then the
/// workspace's pending signals are classified oldest first, one saved transaction each, until the daily token budget is
/// reached or a call fails. A failure leaves the signal pending (needs_human after the last attempt) and stops this call.
/// The whole pass holds the workspace's triage lock, so overlapping runs never classify the same signal twice.
/// </summary>
internal sealed class SignalTriage(
    TriageDbContext db,
    ISignalReader reader,
    SignalClassifier classifier,
    ITriageLock triageLock,
    IOptions<TriageOptions> options,
    IClock clock) : ISignalTriage
{
    public async Task<TriageResult> TriageAsync(Guid workspaceId, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signalIds);
        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.triage");
        await using var held = await triageLock.AcquireAsync(workspaceId, cancellationToken).ConfigureAwait(false);
        await QueueAsync(workspaceId, signalIds, cancellationToken).ConfigureAwait(false);

        var pending = await db.Classifications
            .Where(c => c.WorkspaceId == workspaceId && c.Status == TriageStatus.Pending)
            .OrderBy(c => c.QueuedAt).ThenBy(c => c.SignalId)
            .Take(options.Value.MaxPerCall)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (pending.Count == 0)
        {
            return TriageResult.Empty;
        }

        var signals = (await reader.ReadAsync(workspaceId, pending.Select(p => p.SignalId).ToList(), cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.SignalId);
        var tally = new TriageTally(await UsedTodayAsync(workspaceId, cancellationToken).ConfigureAwait(false));
        var grouper = new CandidateGrouper(db);
        foreach (var record in pending)
        {
            if (!await StepAsync(workspaceId, record, signals.GetValueOrDefault(record.SignalId), grouper, tally, cancellationToken).ConfigureAwait(false))
            {
                break;
            }
        }

        var left = await db.Classifications
            .CountAsync(c => c.WorkspaceId == workspaceId && c.Status == TriageStatus.Pending, cancellationToken)
            .ConfigureAwait(false);
        activity?.SetTag("partneros.triage.sent", tally.Sent);
        return tally.ToResult(left);
    }

    /// <returns>False when this call should stop: the budget is reached or the call failed.</returns>
    private async Task<bool> StepAsync(
        Guid workspaceId, SignalClassification record, SignalForTriage? signal, CandidateGrouper grouper, TriageTally tally, CancellationToken ct)
    {
        var now = clock.UtcNow;
        if (signal is null)
        {
            record.Skip("signal_unavailable", now);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }

        record.Describe(signal.Key, signal.Source, signal.ReceivedAt);
        record.FlagInjection(InjectionRules.Check(signal.Title, signal.Body));
        var budget = options.Value.DailyTokenBudget;
        if (budget > 0 && tally.UsedToday >= budget)
        {
            tally.BudgetReached = true;
            return false;
        }

        ClassificationResult result;
        try
        {
            result = await classifier.ClassifyAsync(TriageMapping.ToRequest(signal, workspaceId), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            await RecordFailureAsync(workspaceId, record, signal, ex.GetType().Name, grouper, tally, ct).ConfigureAwait(false);
            return false;
        }

        var totals = TriageMapping.Totals(result);
        tally.Add(totals, result.Redaction);
        record.FlagSecrets(result.Redaction?.Secrets ?? 0);
        if (result is { Status: ClassificationStatus.Classified, Classification: { } value })
        {
            record.Classify(TriageMapping.ToFields(value, signal), totals, now);
            tally.Group(await grouper.GroupAsync(workspaceId, signal, value, now, ct).ConfigureAwait(false), needsHuman: false);
        }
        else
        {
            // A low-confidence answer keeps its fields for the reviewer, but sets no urgency and links nothing (US-2).
            var fields = result.Classification is { } withheld ? TriageMapping.ToFields(withheld, signal) : null;
            record.SendToHuman(result.NeedsHumanReason ?? Reasons.ValidationFailed, totals, now, fields);
            tally.Group(await grouper.GroupAsync(workspaceId, signal, null, now, ct).ConfigureAwait(false), needsHuman: true);
        }

        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return true;
    }

    /// <summary>Counts a failed call; at the last attempt the signal goes to the queue as needs_human.</summary>
    private async Task RecordFailureAsync(
        Guid workspaceId, SignalClassification record, SignalForTriage signal, string errorType, CandidateGrouper grouper,
        TriageTally tally, CancellationToken ct)
    {
        var now = clock.UtcNow;
        tally.Fail(errorType);
        if (record.Fail(errorType, options.Value.MaxAttempts, now))
        {
            tally.Group(await grouper.GroupAsync(workspaceId, signal, null, now, ct).ConfigureAwait(false), needsHuman: true);
        }

        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Idempotent: an id already queued or done is left as it is.</summary>
    private async Task QueueAsync(Guid workspaceId, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken)
    {
        var ids = signalIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var known = await db.Classifications
            .Where(c => ids.Contains(c.SignalId))
            .Select(c => c.SignalId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var now = clock.UtcNow;
        foreach (var id in ids.Except(known))
        {
            db.Classifications.Add(SignalClassification.Queue(workspaceId, id, now));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tokens this workspace spent since 00:00 UTC (ADR-0017 §6).</summary>
    private async Task<long> UsedTodayAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        return await db.Classifications
            .Where(c => c.WorkspaceId == workspaceId && c.ClassifiedAt >= dayStart)
            .SumAsync(c => c.InputTokens + c.OutputTokens, cancellationToken)
            .ConfigureAwait(false);
    }
}
