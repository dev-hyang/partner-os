using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace PartnerOs.Persistence;

internal sealed class ModuleDatabase<TContext>(IServiceScopeFactory scopes, string module, string schema)
    : IModuleDatabase
    where TContext : DbContext
{
    public string ModuleName { get; } = module;

    public string Schema { get; } = schema;

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        return await context.Database.CanConnectAsync(cancellationToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        var sql = context.GetService<ISqlGenerationHelper>();
        var tables = context.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null)
            .Select(e => sql.DelimitIdentifier(e.GetTableName()!, e.GetSchema() ?? Schema))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (tables.Count == 0)
        {
            return;
        }

#pragma warning disable EF1003 // Table names come from the EF model and are quoted; no input reaches this statement.
        await context.Database.ExecuteSqlRawAsync("TRUNCATE TABLE " + string.Join(", ", tables), cancellationToken);
#pragma warning restore EF1003
    }
}
