using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PartnerOs.Scheduling.Domain;

namespace PartnerOs.Scheduling.Runs;

/// <summary>Takes runs off the queue and executes up to <see cref="SchedulingOptions.MaxConcurrentRuns"/> at once.</summary>
internal sealed partial class ScanRunWorker(
    ScanQueue queue, IServiceScopeFactory scopes, IOptions<SchedulingOptions> options, ILogger<ScanRunWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var slots = new SemaphoreSlim(Math.Max(1, options.Value.MaxConcurrentRuns));
        var running = new List<Task>();
        try
        {
            await foreach (var parameters in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                await slots.WaitAsync(stoppingToken).ConfigureAwait(false);
                running.RemoveAll(t => t.IsCompleted);
                running.Add(RunOneAsync(parameters, slots, stoppingToken));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: running scans see the same token and finish as cancelled.
        }

        await Task.WhenAll(running).ConfigureAwait(false);
    }

    private async Task RunOneAsync(RunParameters parameters, SemaphoreSlim slots, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Yield();
            await using var scope = scopes.CreateAsyncScope();
            var executor = scope.ServiceProvider.GetRequiredService<ScanRunExecutor>();
            var run = await executor.ExecuteAsync(parameters, stoppingToken).ConfigureAwait(false);
            LogRunFinished(logger, run.Id, run.Status);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The run log could not be written (for example the database is down); operators see it here.
            LogRunCrashed(logger, ex.GetType().Name);
        }
        catch (OperationCanceledException)
        {
            // Host is stopping.
        }
        finally
        {
            slots.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scan run {RunId} finished: {Status}")]
    private static partial void LogRunFinished(ILogger logger, Guid runId, ScanRunStatus status);

    [LoggerMessage(Level = LogLevel.Error, Message = "Scan run could not be executed: {ErrorType}")]
    private static partial void LogRunCrashed(ILogger logger, string errorType);
}
