using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PartnerOs.SharedKernel;

namespace PartnerOs.Persistence.Outbox;

internal sealed class OutboxStore<TContext>(IServiceScopeFactory scopes, string module) : IOutboxStore
    where TContext : DbContext
{
    private const int BatchSize = 20;

    public string ModuleName { get; } = module;

    public async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<TContext>();
        var publisher = services.GetRequiredService<IntegrationEventPublisher>();
        var clock = services.GetRequiredService<IClock>();

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var batch = await context.Set<OutboxMessage>()
            .FromSqlRaw(ClaimSql(context))
            .ToListAsync(cancellationToken);

        foreach (var message in batch)
        {
            await DispatchOneAsync(publisher, message, clock, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return batch.Count;
    }

    private static async Task DispatchOneAsync(
        IntegrationEventPublisher publisher, OutboxMessage message, IClock clock, CancellationToken cancellationToken)
    {
        try
        {
            await publisher.PublishAsync(message.Type, message.Payload, cancellationToken);
            message.MarkProcessed(clock.UtcNow);
        }
#pragma warning disable CA1031 // A failing handler must not stop the batch; the failure is recorded and retried.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            message.MarkFailed(ex.GetType().Name);
        }
    }

    /// <summary>
    /// Claims pending rows with SKIP LOCKED so two instances (for example during a deploy) never
    /// dispatch the same message at the same time. Identifiers come from the EF model, not from input.
    /// </summary>
    private static string ClaimSql(TContext context)
    {
        var entity = context.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException("The module model has no outbox; call AddOutbox().");
        var table = $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
        return string.Concat(
            "SELECT * FROM ", table,
            " WHERE processed_at IS NULL AND attempts < ", OutboxMessage.MaxAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
            " ORDER BY occurred_at LIMIT ", BatchSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            " FOR UPDATE SKIP LOCKED");
    }
}
