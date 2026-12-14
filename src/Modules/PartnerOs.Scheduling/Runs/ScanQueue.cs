using System.Threading.Channels;
using Microsoft.Extensions.Options;
using PartnerOs.Scheduling.Domain;

namespace PartnerOs.Scheduling.Runs;

/// <summary>
/// In-process queue shared by scheduled, catch-up and manual runs (ADR-0009 §4). The worker takes runs off it
/// concurrently, so an overlapping trigger reaches the source lock and is recorded as skipped instead of
/// waiting silently behind the running scan (PRD S1 US-7).
/// </summary>
internal sealed class ScanQueue(IOptions<SchedulingOptions> options)
{
    private readonly Channel<RunParameters> channel = Channel.CreateBounded<RunParameters>(
        new BoundedChannelOptions(Math.Max(1, options.Value.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

    public ChannelReader<RunParameters> Reader => channel.Reader;

    public bool TryEnqueue(RunParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return channel.Writer.TryWrite(parameters);
    }
}
