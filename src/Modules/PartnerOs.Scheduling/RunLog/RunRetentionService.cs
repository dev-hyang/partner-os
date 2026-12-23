using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PartnerOs.Scheduling.RunLog;

/// <summary>
/// Runs <see cref="RunRetention"/> at start-up and then every <see cref="SchedulingOptions.RetentionInterval"/>.
/// Off with the scheduler (<see cref="SchedulingOptions.Enabled"/>). A failed pass is logged and the loop goes on;
/// deleting is idempotent, so two instances running a pass at once only repeat work.
/// </summary>
internal sealed partial class RunRetentionService(
    IServiceScopeFactory scopes, IOptions<SchedulingOptions> options, TimeProvider time, ILogger<RunRetentionService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.RetentionInterval, time);
        do
        {
            await PurgeOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private async Task PurgeOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var retention = scope.ServiceProvider.GetRequiredService<RunRetention>();
            var results = await retention.PurgeAsync(stoppingToken).ConfigureAwait(false);
            var runs = results.Sum(r => r.Runs);
            var unacknowledged = results.Sum(r => r.UnacknowledgedFailures);
            if (runs > 0)
            {
                LogPurged(logger, runs, results.Count, options.Value.RunRetentionDays, unacknowledged);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPurgeFailed(logger, ex.GetType().Name);
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Run retention removed {Runs} run(s) in {Workspaces} workspace(s), older than {Days} days; {Unacknowledged} were failures nobody acknowledged")]
    private static partial void LogPurged(ILogger logger, int runs, int workspaces, int days, int unacknowledged);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run retention pass failed: {ErrorType}")]
    private static partial void LogPurgeFailed(ILogger logger, string errorType);
}
