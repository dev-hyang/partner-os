namespace PartnerOs.Persistence.Outbox;

/// <summary>One module's outbox, as seen by the dispatcher.</summary>
public interface IOutboxStore
{
    string ModuleName { get; }

    /// <summary>Dispatches up to one batch of pending messages; returns how many were handled.</summary>
    Task<int> DispatchBatchAsync(CancellationToken cancellationToken);
}
