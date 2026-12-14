using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PartnerOs.Persistence.Outbox;

/// <summary>Background worker that drains every module's outbox (ADR-0002 §3, ADR-0013).</summary>
public sealed class OutboxDispatcher(IEnumerable<IOutboxStore> stores, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var handled = 0;
            foreach (var store in stores)
            {
                handled += await DrainSafelyAsync(store, stoppingToken);
            }

            if (handled == 0)
            {
                await Task.Delay(IdleDelay, stoppingToken);
            }
        }
    }

    private async Task<int> DrainSafelyAsync(IOutboxStore store, CancellationToken stoppingToken)
    {
        try
        {
            return await store.DispatchBatchAsync(stoppingToken);
        }
#pragma warning disable CA1031 // The worker must survive a database outage and retry later.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogWarning("Outbox dispatch for {Module} failed: {ErrorType}", store.ModuleName, ex.GetType().Name);
            return 0;
        }
    }
}
