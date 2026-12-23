namespace PartnerOs.Persistence;

/// <summary>What the host may do with a module's database without knowing its DbContext.</summary>
public interface IModuleDatabase
{
    string ModuleName { get; }

    string Schema { get; }

    Task MigrateAsync(CancellationToken cancellationToken);

    Task<bool> CanConnectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every row of the module's tables in one statement; the schema and the migration history stay. Only the
    /// demo reset calls this, after its own checks (ADR-0011 §1). It cannot be undone.
    /// </summary>
    Task ClearAsync(CancellationToken cancellationToken);
}
