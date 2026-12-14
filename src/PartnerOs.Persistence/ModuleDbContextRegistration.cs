using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Persistence;

public static class ModuleDbContextRegistration
{
    /// <summary>
    /// Registers a module's DbContext on its own schema, with its own migrations history table,
    /// plus the module's database handle and outbox store.
    /// </summary>
    /// <param name="npgsql">Module-specific provider options, for example pgvector type mapping.</param>
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services, string module, string schema, Action<NpgsqlDbContextOptionsBuilder>? npgsql = null)
        where TContext : DbContext
    {
        services.AddDbContext<TContext>((provider, options) =>
        {
            var database = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseModuleNpgsql(database.BuildConnectionString(), schema, npgsql);
        });
        services.AddSingleton<IModuleDatabase>(provider =>
            new ModuleDatabase<TContext>(provider.GetRequiredService<IServiceScopeFactory>(), module, schema));
        services.AddSingleton<IOutboxStore>(provider =>
            new OutboxStore<TContext>(provider.GetRequiredService<IServiceScopeFactory>(), module));
        return services;
    }

    /// <summary>Shared Npgsql settings; also used by the design-time factories.</summary>
    public static DbContextOptionsBuilder UseModuleNpgsql(
        this DbContextOptionsBuilder options, string connectionString, string schema,
        Action<NpgsqlDbContextOptionsBuilder>? configure = null)
    {
        return options
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", schema);
                configure?.Invoke(npgsql);
            })
            .UseSnakeCaseNamingConvention();
    }
}
