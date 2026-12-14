using Polly;
using Polly.Retry;

namespace PartnerOs.Scheduling.Runs;

/// <summary>
/// Retries one source scan with exponential backoff and jitter, at most <see cref="SchedulingOptions.MaxRetries"/>
/// times (ADR-0009 §7). Cancellation is never retried. Counts retries for the run log.
/// </summary>
internal sealed class SourceRetry
{
    private readonly ResiliencePipeline pipeline;

    public SourceRetry(SchedulingOptions options, Action<Exception, int> onRetry)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(onRetry);
        pipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = options.MaxRetries,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = options.RetryBaseDelay,
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => ex is not OperationCanceledException),
                OnRetry = args =>
                {
                    Retries++;
                    if (args.Outcome.Exception is { } error)
                    {
                        onRetry(error, args.AttemptNumber + 1);
                    }

                    return default;
                },
            })
            .Build();
    }

    public int Retries { get; private set; }

    public ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> action, CancellationToken cancellationToken) =>
        pipeline.ExecuteAsync(action, cancellationToken);
}
