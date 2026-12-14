using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Domain;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Intake.Persistence;

internal sealed class IntakeDbContext(DbContextOptions<IntakeDbContext> options) : DbContext(options)
{
    public const string Schema = "intake";

    public DbSet<Signal> Signals => Set<Signal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.Entity<Signal>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Source).HasMaxLength(40);
            entity.Property(s => s.SourceId).HasMaxLength(200);
            entity.Property(s => s.Version).HasMaxLength(40);
            entity.Property(s => s.Origin).HasMaxLength(20);
            entity.Property(s => s.Url).HasMaxLength(2000);
            entity.Property(s => s.Author).HasMaxLength(200);
            entity.Property(s => s.Title).HasMaxLength(Signal.MaxTitleLength);
            entity.Property(s => s.FilterDecision).HasMaxLength(100);
            entity.Property(s => s.Untrusted).HasDefaultValue(true);
            entity.Property(s => s.Attributes)
                .HasColumnType("jsonb")
                .HasConversion(JsonColumnConverter.StringMap, JsonColumnConverter.StringMapComparer);
            entity.HasIndex(s => new { s.WorkspaceId, s.Source, s.SourceId, s.Version }).IsUnique();
            entity.HasIndex(s => s.Origin);
        });
    }
}
