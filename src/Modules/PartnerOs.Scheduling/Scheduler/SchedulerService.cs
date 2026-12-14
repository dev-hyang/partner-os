using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PartnerOs.Scheduling.Scheduler;

/// <summary>
/// The scheduler loop (ADR-0009 §2): a tick at start-up (which records missed fires and catches up) and then every
/// <see cref="SchedulingOptions.TickInterval"/>. A failed tick is logged and the loop goes on.
/// </summary>
internal sealed partial class SchedulerService(
    IServiceScopeFactory scopes, IOptions<SchedulingOptions> options, TimeProvider time, ILogger<SchedulerService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.TickInterval, time);
        do
        {
            await TickOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private async Task TickOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var ticker = scope.ServiceProvider.GetRequiredService<ScheduleTicker>();
            var queued = await ticker.TickAsync(stoppingToken).ConfigureAwait(false);
            if (queued > 0)
            {
                LogQueued(logger, queued);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogTickFailed(logger, ex.GetType().Name);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduler queued {Count} run(s)")]
    private static partial void LogQueued(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduler tick failed: {ErrorType}")]
    private static partial void LogTickFailed(ILogger logger, string errorType);
}
