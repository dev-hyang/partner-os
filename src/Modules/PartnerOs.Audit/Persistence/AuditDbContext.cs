using Microsoft.EntityFrameworkCore;
using PartnerOs.Audit.Domain;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Audit.Persistence;

internal sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public const string Schema = "audit";

    public DbSet<AuditEvent> Events => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.ToTable("audit_events", t => t.HasCheckConstraint("ck_audit_events_level", "level BETWEEN 0 AND 3"));
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Actor).HasMaxLength(200);
            entity.Property(e => e.Action).HasMaxLength(100);
            entity.Property(e => e.Target).HasMaxLength(500);
            entity.Property(e => e.Decision).HasConversion(new SnakeCaseEnumConverter<AuditDecision>()).HasMaxLength(20);
            entity.Property(e => e.TraceId).HasMaxLength(64);
            entity.Property(e => e.Details).HasColumnType("jsonb");
            entity.Property(e => e.Before).HasColumnType("jsonb");
            entity.Property(e => e.After).HasColumnType("jsonb");
            entity.HasIndex(e => new { e.WorkspaceId, e.At });
            entity.HasIndex(e => new { e.WorkspaceId, e.Actor, e.At });
        });
    }
}
