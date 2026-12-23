namespace PartnerOs.Scheduling.Contracts;

/// <summary>The configured sources and when each was last scanned, for the Sources settings tab (PRD S1 §5.6).</summary>
public interface ISourceScans
{
    /// <summary>Names only: a source's connection stays in the instance's own configuration.</summary>
    IReadOnlyList<string> Sources { get; }

    /// <summary>The newest scan of each source that is still in the run log. A skipped source was not scanned.</summary>
    Task<IReadOnlyDictionary<string, SourceLastScan>> LatestAsync(Guid workspaceId, CancellationToken cancellationToken);
}

/// <param name="Status"><c>running</c>, <c>succeeded</c> or <c>failed</c>; the run holds the details.</param>
public sealed record SourceLastScan(Guid RunId, string Status, DateTimeOffset StartedAt);
