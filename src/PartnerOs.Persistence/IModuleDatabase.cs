namespace PartnerOs.Persistence;

/// <summary>What the host may do with a module's database without knowing its DbContext.</summary>
public interface IModuleDatabase
{
    string ModuleName { get; }

    string Schema { get; }

    Task MigrateAsync(CancellationToken cancellationToken);

    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
