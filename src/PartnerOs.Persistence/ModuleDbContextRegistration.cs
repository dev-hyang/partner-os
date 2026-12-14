using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Persistence;

public static class ModuleDbContextRegistration
{
    /// <summary>
    /// Registers a module's DbContext on its own schema, with its own migrations history table,
    /// plus the module's database handle and outbox store.
    /// </summary>
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services, string module, string schema)
        where TContext : DbContext
    {
        services.AddDbContext<TContext>((provider, options) =>
        {
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseModuleNpgsql(database.BuildConnectionString(), schema);
        });
        services.AddSingleton<IModuleDatabase>(provider =>
            new ModuleDatabase<TContext>(provider.GetRequiredService<IServiceScopeFactory>(), module, schema));
        services.AddSingleton<IOutboxStore>(provider =>
            new OutboxStore<TContext>(provider.GetRequiredService<IServiceScopeFactory>(), module));
        return services;
    }

    /// <summary>Shared Npgsql settings; also used by the design-time factories.</summary>
    public static DbContextOptionsBuilder UseModuleNpgsql(
        this DbContextOptionsBuilder options, string connectionString, string schema)
    {
        return options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention();
    }
}
