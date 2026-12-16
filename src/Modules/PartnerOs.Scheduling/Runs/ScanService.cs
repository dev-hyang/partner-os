using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.Scheduling.Domain;
using PartnerOs.Scheduling.Persistence;

namespace PartnerOs.Scheduling.Runs;

/// <summary>Manual "Scan now" (trigger = user), through the same executor as scheduled runs (ADR-0009 §4).</summary>
internal sealed class ScanService(ScanQueue queue, ScanRunExecutor executor, SchedulingDbContext db) : IScanService
{
    public bool Enqueue(ScanNowRequest request) => queue.TryEnqueue(ToParameters(request));

    public async Task<ScanRunSummary> RunAsync(ScanNowRequest request, CancellationToken cancellationToken)
    {
        var run = await executor.ExecuteAsync(ToParameters(request), cancellationToken).ConfigureAwait(false);
        var sources = await db.RunSources.AsNoTracking()
            .Where(s => s.RunId == run.Id)
            .OrderBy(s => s.Source)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new ScanRunSummary(
            run.Id, run.Trigger, Snake(run.Status),
            sources.Select(s => new ScanSourceSummary(
                s.Source, Snake(s.Status),
                s.Fetched, s.Filtered, s.New, s.Duplicates, s.Retries, s.Error, s.NeedsHuman)).ToList(),
            run.Tokens, run.CostUsd);
    }

    private static string Snake<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static RunParameters ToParameters(ScanNowRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RunParameters(request.WorkspaceId, ScanRun.UserTrigger, request.Sources, request.LookBack);
    }
}
