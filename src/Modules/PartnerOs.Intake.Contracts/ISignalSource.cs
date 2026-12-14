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

public sealed record SourcePage(IReadOnlyList<NormalizedSignal> Signals, string? NextCursor);

public static class SignalOrigins
{
    /// <summary>Reads synthetic fixture files; the only origin allowed in the demo instance (ADR-0011 §5).</summary>
    public const string Fixture = "fixture";

    /// <summary>Wraps a real system through MCP; lives outside this repository (ADR-0005).</summary>
    public const string Mcp = "mcp";
}
