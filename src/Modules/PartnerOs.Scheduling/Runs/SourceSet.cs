using PartnerOs.Scheduling.RunLog;

namespace PartnerOs.Scheduling.Runs;

/// <summary>What a run may scan: the instance's configured sources, less the ones turned off in Settings → Sources.</summary>
internal sealed record SourceSet(IReadOnlyList<string> Configured, IReadOnlySet<string> TurnedOff)
{
    public bool CanScan(string source) => Configured.Contains(source) && !TurnedOff.Contains(source);

    /// <summary>Why a run left the source out. One that could be scanned is held by another run.</summary>
    public SkipReason WhySkipped(string source) =>
        !Configured.Contains(source) ? SkipReason.NotConfigured
        : TurnedOff.Contains(source) ? SkipReason.TurnedOff
        : SkipReason.AlreadyRunning;

    /// <summary>Why a run that scanned nothing was skipped as a whole.</summary>
    public string WhyNothingRan(IReadOnlyList<string> requested) =>
        requested.Any(CanScan) ? "already running"
        : requested.Any(Configured.Contains) ? "turned off in settings"
        : "no configured source";
}
