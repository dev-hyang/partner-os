using System.Collections.Concurrent;

namespace PartnerOs.Scheduling.Runs;

/// <summary>
/// The runs executing in this process, so "Cancel" (PRD S1 §5.4) can stop one. S1 runs one process (ADR-0002); a run
/// started by another instance is not found here, and the API says so rather than pretending.
/// </summary>
internal sealed class RunCancellation
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> running = new();

    /// <summary>A token that fires when the host stops or someone cancels the run; dispose it when the run ends.</summary>
    public Registration Register(Guid runId, CancellationToken stopping)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        running[runId] = source;
        return new Registration(this, runId, source);
    }

    public bool IsRunning(Guid runId) => running.ContainsKey(runId);

    /// <summary>False when the run is not executing in this process.</summary>
    public bool Cancel(Guid runId)
    {
        if (!running.TryGetValue(runId, out var source))
        {
            return false;
        }

        try
        {
            source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    internal sealed class Registration(RunCancellation owner, Guid runId, CancellationTokenSource source) : IDisposable
    {
        public CancellationToken Token => source.Token;

        public void Dispose()
        {
            owner.running.TryRemove(new KeyValuePair<Guid, CancellationTokenSource>(runId, source));
            source.Dispose();
        }
    }
}
