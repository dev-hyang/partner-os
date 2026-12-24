namespace PartnerOs.Intake.Contracts;

/// <summary>
/// Port for a signal source (ADR-0004). Adapters map fields only; they never interpret content (ADR-0006).
/// </summary>
public interface ISignalSource
{
    /// <summary>Source kind of the signals, for example "email" or "tracker".</summary>
    string Source { get; }

    /// <summary>Adapter family, see <see cref="SignalOrigins"/>.</summary>
    string Origin { get; }

    /// <summary>Returns the signals after <paramref name="cursor"/> (null = from the start) and the next cursor.</summary>
    Task<SourcePage> PollAsync(string? cursor, CancellationToken cancellationToken);

    Task<NormalizedSignal?> GetAsync(string sourceId, CancellationToken cancellationToken);
}

/// <param name="Last">True when the source has nothing after this page, so the scan does not ask again.</param>
public sealed record SourcePage(IReadOnlyList<NormalizedSignal> Signals, string? NextCursor, bool Last = false);

/// <summary>
/// A source whose items wait in a place that must be cleared once they are stored, such as the inbox folder (ADR-0022 §5).
/// The other side already chose what to deliver, so the first-scan look-back does not apply.
/// </summary>
public interface IDeliveredSource : ISignalSource
{
    /// <summary>
    /// Clears what the last poll of this scan returned. Called only after the signals are committed, and never throws for an
    /// item it cannot clear: that item is polled again and recognised as stored.
    /// </summary>
    /// <returns>Counts per code for the run log, for example rejected items.</returns>
    IReadOnlyDictionary<string, int> Acknowledge(SourceDelivery delivery);

    /// <summary>Reads everything waiting. <see cref="ISignalSource.PollAsync"/> returns the same signals.</summary>
    Task<SourceDelivery> ReceiveAsync(string? cursor, CancellationToken cancellationToken);
}

/// <param name="Accepted">The items behind the page's signals.</param>
/// <param name="Rejected">Items that failed the schema; none of them is in the page.</param>
/// <param name="Busy">Items that could not be read yet; they stay for the next scan.</param>
public sealed record SourceDelivery(
    SourcePage Page, IReadOnlyList<DeliveredItem> Accepted, IReadOnlyList<RejectedItem> Rejected, int Busy);

/// <param name="Name">Where the item waits, for example a file name.</param>
/// <param name="Stamp">When it was written; an item replaced since the poll is not cleared.</param>
public sealed record DeliveredItem(string Name, DateTimeOffset Stamp);

/// <param name="Reason">For the person fixing the export. It may name a field of the item, so it never goes to the run log.</param>
public sealed record RejectedItem(DeliveredItem Item, string Reason);

public static class SignalOrigins
{
    /// <summary>Reads synthetic fixture files; the only origin allowed in the demo instance (ADR-0011 §5).</summary>
    public const string Fixture = "fixture";

    /// <summary>Wraps a real system through MCP; lives outside this repository (ADR-0005).</summary>
    public const string Mcp = "mcp";

    /// <summary>Reads files a connector export wrote to the local inbox; allowed only in the work instance (ADR-0022).</summary>
    public const string DropFolder = "drop-folder";
}
