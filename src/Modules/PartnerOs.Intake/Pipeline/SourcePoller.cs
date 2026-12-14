using PartnerOs.Intake.Contracts;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Pipeline;

/// <param name="NextCursor">The cursor after the last page; null when the source returned none.</param>
internal sealed record PollResult(IReadOnlyList<NormalizedSignal> Signals, string? NextCursor, int Pages);

/// <summary>The poll step: reads pages from a source until it has nothing more after the cursor.</summary>
internal static class SourcePoller
{
    public static async Task<PollResult> PollAllAsync(
        ISignalSource source, string? cursor, int maxPages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var activity = PartnerOsTelemetry.Source.StartActivity("pipeline.poll");
        activity?.SetTag("partneros.source", source.Source);

        var signals = new List<NormalizedSignal>();
        var current = cursor;
        var pages = 0;
        while (pages < maxPages)
        {
            var page = await source.PollAsync(current, cancellationToken).ConfigureAwait(false);
            pages++;
            signals.AddRange(page.Signals);

            // Stop when the source has nothing new or the cursor does not move (guards against a stuck adapter).
            if (page.Signals.Count == 0 || page.NextCursor is null || page.NextCursor == current)
            {
                current = page.NextCursor ?? current;
                break;
            }

            current = page.NextCursor;
        }

        activity?.SetTag("partneros.fetched", signals.Count);
        return new PollResult(signals, current, pages);
    }
}
