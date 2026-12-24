using System.Globalization;
using System.Text.Json;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Mapping;
using PartnerOs.SharedKernel;

namespace PartnerOs.Intake.Inbox;

/// <summary>
/// Reads one source's files from the connector bridge's inbox (ADR-0022): one JSON file per item, checked against the
/// published schema and mapped like a fixture. Polling changes nothing on disk; files are cleared or moved to
/// <c>rejected</c> only after the scan's commit, so a crash leaves them for the next scan, which recognises what it stored.
/// </summary>
/// <remarks>
/// The cursor is the newest received time seen. It is shown in the run log only: a file that arrives late with an older
/// time is still read, because every waiting file is.
/// </remarks>
internal sealed class DropFolderSource(string source, BridgeOptions options, IClock clock) : IDeliveredSource
{
    /// <summary>Files per scan; more wait for the next one.</summary>
    public const int MaxFiles = 500;

    public const long MaxFileBytes = 1024 * 1024;

    /// <summary>A file this new that does not parse may still be being written.</summary>
    private static readonly TimeSpan WriteGrace = TimeSpan.FromMinutes(1);

    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    private readonly InboxSchema schema = InboxSchema.For(source);
    private readonly InboxFolder folder = new(options.InboxRoot, source);

    public string Source { get; } = source;

    public string Origin => SignalOrigins.DropFolder;

    public async Task<SourcePage> PollAsync(string? cursor, CancellationToken cancellationToken) =>
        (await ReceiveAsync(cursor, cancellationToken).ConfigureAwait(false)).Page;

    public async Task<NormalizedSignal?> GetAsync(string sourceId, CancellationToken cancellationToken) =>
        (await PollAsync(null, cancellationToken).ConfigureAwait(false)).Signals.LastOrDefault(s => s.Provenance.SourceId == sourceId);

    public async Task<SourceDelivery> ReceiveAsync(string? cursor, CancellationToken cancellationToken)
    {
        var signals = new List<NormalizedSignal>();
        var accepted = new List<DeliveredItem>();
        var rejected = new List<RejectedItem>();
        var busy = 0;
        foreach (var file in folder.Waiting(MaxFiles))
        {
            var item = new DeliveredItem(file.Name, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
            var (signal, problem) = await ReadAsync(file, item.Stamp, cancellationToken).ConfigureAwait(false);
            if (signal is not null)
            {
                signals.Add(signal);
                accepted.Add(item);
            }
            else if (problem is not null)
            {
                rejected.Add(new RejectedItem(item, problem));
            }
            else
            {
                busy++;
            }
        }

        return new SourceDelivery(new SourcePage(signals, NextCursor(cursor, signals), Last: true), accepted, rejected, busy);
    }

    public IReadOnlyDictionary<string, int> Acknowledge(SourceDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        var now = clock.UtcNow;
        var items = delivery.Accepted.Concat(delivery.Rejected.Select(r => r.Item)).ToList();
        if (items.Count > 0)
        {
            folder.RememberExport(items.Max(i => i.Stamp));
        }

        var notCleared = delivery.Accepted.Count(i => !folder.Clear(i.Name, i.Stamp, options.KeepIngestedDays > 0, now))
            + delivery.Rejected.Count(r => !folder.Reject(r.Item.Name, r.Item.Stamp, r.Reason));
        folder.PurgeProcessed(now.AddDays(-options.KeepIngestedDays));
        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [PollCodes.Rejected] = delivery.Rejected.Count,
            [PollCodes.Busy] = delivery.Busy,
            [PollCodes.NotCleared] = notCleared,
            [PollCodes.NoNewFiles] = items.Count + delivery.Busy == 0 ? 1 : 0,
        };
    }

    /// <returns>The signal, or why the file is invalid, or neither when it cannot be read yet.</returns>
    private async Task<(NormalizedSignal? Signal, string? Problem)> ReadAsync(
        FileInfo file, DateTimeOffset stamp, CancellationToken cancellationToken)
    {
        try
        {
            if (file.Length > MaxFileBytes)
            {
                return (null, "$: the file is larger than 1 MB");
            }

            await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var document = await JsonDocument.ParseAsync(stream, Strict, cancellationToken).ConfigureAwait(false);
            return schema.FindProblem(document.RootElement) is { } problem ? (null, problem) : (Map(document.RootElement), null);
        }
        catch (JsonException)
        {
            return clock.UtcNow - stamp < WriteGrace ? (null, null) : (null, "$: not valid JSON, or a field appears twice");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    private NormalizedSignal Map(JsonElement item) => SourceItemMapper.Map(Source, item, new SourceProvenance(
        Source, item.GetProperty("id").GetString()!, item.GetProperty("version").GetString()!,
        new Uri(item.GetProperty("url").GetString()!), clock.UtcNow, Origin));

    private static string? NextCursor(string? cursor, List<NormalizedSignal> signals)
    {
        if (signals.Count == 0)
        {
            return cursor;
        }

        var newest = signals.Max(s => s.ReceivedAt).ToString("O", CultureInfo.InvariantCulture);
        return DateTimeOffset.TryParse(cursor, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && string.CompareOrdinal(cursor, newest) > 0 ? cursor : newest;
    }
}
