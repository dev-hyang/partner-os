using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Matching;
using PartnerOs.Intake.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Pipeline;

/// <summary>
/// Scans one source: poll from the stored cursor, skip items already stored, filter, embed and match, then save
/// the signals, their embeddings and the new cursor in one transaction. Re-running a scan creates no duplicates
/// (PRD S1 §8 reliability). One scan per source at a time is the caller's job (ADR-0009 §3 advisory lock).
/// </summary>
internal sealed class SourceScanner(
    IntakeDbContext db, SignalSourceRegistry registry, SignalBatchProcessor processor, IClock clock) : ISourceScanner
{
    /// <summary>Upper bound on pages per scan, so a misbehaving adapter cannot loop forever.</summary>
    public const int MaxPages = 200;

    public IReadOnlyList<string> Sources => registry.Sources.Select(s => s.Source).ToList();

    public async Task<SourceScanResult> ScanAsync(SourceScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var source = registry.Find(request.Source)
            ?? throw new InvalidOperationException($"Source '{request.Source}' is not configured.");

        using var activity = PartnerOsTelemetry.Source.StartActivity("intake.scan");
        activity?.SetTag("partneros.source", request.Source);

        var cursor = await LoadCursorAsync(request, cancellationToken).ConfigureAwait(false);
        var cursorBefore = cursor.Cursor;
        var poll = await SourcePoller.PollAllAsync(source, cursorBefore, MaxPages, cancellationToken).ConfigureAwait(false);

        var fresh = await ExcludeStoredAsync(request.WorkspaceId, poll.Signals, cancellationToken).ConfigureAwait(false);
        var (inWindow, outside) = ApplyLookBack(
            fresh, cursorBefore, poll.Delivery is null ? request.LookBack : null);

        var index = new PgvectorCandidateIndex(db, request.WorkspaceId, processor.ModelId);
        var items = inWindow.Select(s => (Guid.CreateVersion7(), s)).ToList();
        var batch = await processor.ProcessAsync(items, index, cancellationToken).ConfigureAwait(false);

        Stage(request.WorkspaceId, batch);
        cursor.Advance(poll.NextCursor ?? cursorBefore, clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Only now: a crash before the commit must leave the delivered items where they are (ADR-0022 §5).
        var acknowledged = poll.Delivery is null ? null : ((IDeliveredSource)source).Acknowledge(poll.Delivery);
        return BuildResult(request.Source, cursorBefore, cursor.Cursor, poll, fresh.Count, outside, batch, acknowledged);
    }

    private async Task<SourceCursor> LoadCursorAsync(SourceScanRequest request, CancellationToken cancellationToken)
    {
        var cursor = await db.SourceCursors
            .SingleOrDefaultAsync(c => c.WorkspaceId == request.WorkspaceId && c.Source == request.Source, cancellationToken)
            .ConfigureAwait(false);
        if (cursor is null)
        {
            cursor = SourceCursor.Create(request.WorkspaceId, request.Source);
            db.SourceCursors.Add(cursor);
        }

        return cursor;
    }

    private async Task<List<NormalizedSignal>> ExcludeStoredAsync(
        Guid workspaceId, IReadOnlyList<NormalizedSignal> polled, CancellationToken cancellationToken)
    {
        if (polled.Count == 0)
        {
            return [];
        }

        var source = polled[0].Provenance.Source;
        var ids = polled.Select(s => s.Provenance.SourceId).Distinct().ToList();
        var stored = await db.Signals
            .Where(s => s.WorkspaceId == workspaceId && s.Source == source && ids.Contains(s.SourceId))
            .Select(s => new { s.SourceId, s.Version })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var known = stored.Select(s => (s.SourceId, s.Version)).ToHashSet();

        // Also collapse repeats inside one poll, so the unique index is never hit.
        return polled
            .Where(s => !known.Contains((s.Provenance.SourceId, s.Provenance.Version)))
            .DistinctBy(s => (s.Provenance.SourceId, s.Provenance.Version))
            .ToList();
    }

    /// <summary>The look-back window limits only a source's first scan; afterwards the cursor decides.</summary>
    private (List<NormalizedSignal> InWindow, int Outside) ApplyLookBack(
        List<NormalizedSignal> signals, string? cursorBefore, TimeSpan? lookBack)
    {
        if (cursorBefore is not null || lookBack is null)
        {
            return (signals, 0);
        }

        var since = clock.UtcNow - lookBack.Value;
        var inWindow = signals.Where(s => s.ReceivedAt >= since).ToList();
        return (inWindow, signals.Count - inWindow.Count);
    }

    private void Stage(Guid workspaceId, BatchResult batch)
    {
        foreach (var processed in batch.Signals)
        {
            var signal = Signal.From(processed.Signal, workspaceId, processed.SignalId);
            signal.RecordFilter(processed.Filter.Decision, processed.Filter.Rule);
            db.Signals.Add(signal);
            if (processed.Vector is not null)
            {
                db.SignalEmbeddings.Add(
                    SignalEmbedding.Create(workspaceId, processed.SignalId, batch.EmbeddingModel, processed.Vector, clock.UtcNow));
            }

            var rank = 0;
            foreach (var match in processed.Matches)
            {
                var kind = match.Kind == MatchKind.Duplicate ? "duplicate" : "related";
                db.SignalMatches.Add(SignalMatchRecord.Create(
                    workspaceId, processed.SignalId, match.SignalId, match.Score, kind, match.Evidence, rank++));
            }
        }
    }

    private static SourceScanResult BuildResult(
        string source, string? cursorBefore, string? cursorAfter, PollResult poll, int fresh, int outside, BatchResult batch,
        IReadOnlyDictionary<string, int>? acknowledged)
    {
        var pollBreakdown = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["pages"] = poll.Pages,
            ["unchanged"] = poll.Signals.Count - fresh,
            ["outside_lookback"] = outside,
        };
        foreach (var (code, count) in acknowledged ?? new Dictionary<string, int>())
        {
            pollBreakdown[code] = count;
        }

        var steps = new List<ScanStepReport>
        {
            new(ScanSteps.Poll, poll.Signals.Count, pollBreakdown),
            batch.FilterReport(),
            batch.EmbedReport(),
        };
        return new SourceScanResult(
            source, cursorBefore, cursorAfter,
            Fetched: poll.Signals.Count,
            Filtered: batch.Dropped + outside,
            New: batch.Signals.Count - batch.Dropped,
            Unchanged: poll.Signals.Count - fresh,
            Duplicates: batch.Duplicates,
            Steps: steps,
            KeptSignalIds: batch.Signals.Where(s => s.Filter.Keep).Select(s => s.SignalId).ToList());
    }
}
