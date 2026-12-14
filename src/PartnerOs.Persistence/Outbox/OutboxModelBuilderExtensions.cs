using Microsoft.EntityFrameworkCore;
using PartnerOs.SharedKernel;

namespace PartnerOs.Persistence.Outbox;

public static class OutboxModelBuilderExtensions
{
    public const string TableName = "outbox_messages";

    /// <summary>Adds the outbox table to a module's model (in the module's default schema).</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable(TableName);
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Type).HasMaxLength(200);
            entity.Property(m => m.Payload).HasColumnType("jsonb");
            entity.Property(m => m.LastError).HasMaxLength(200);
            entity.HasIndex(m => m.OccurredAt).HasFilter("processed_at IS NULL");
        });
        return modelBuilder;
    }

    /// <summary>Queues an integration event; it is saved with the caller's SaveChanges (same transaction).</summary>
    public static void AddIntegrationEvent<TEvent>(this DbContext context, IntegrationEventRegistry registry, TEvent integrationEvent)
        where TEvent : IIntegrationEvent
    {
        var message = OutboxMessage.Create(
            integrationEvent.EventId,
            integrationEvent.WorkspaceId,
            registry.NameOf(typeof(TEvent)),
            System.Text.Json.JsonSerializer.Serialize(integrationEvent),
            integrationEvent.OccurredAt);
        context.Set<OutboxMessage>().Add(message);
    }
}
