using Microsoft.EntityFrameworkCore;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Persistence;

internal sealed class TriageDbContext(DbContextOptions<TriageDbContext> options) : DbContext(options)
{
    public const string Schema = "triage";

    public DbSet<Candidate> Candidates => Set<Candidate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.Entity<Candidate>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.State).HasConversion(new SnakeCaseEnumConverter<CandidateState>()).HasMaxLength(20);
            entity.Property(c => c.SignalIds).HasColumnType("uuid[]");
            entity.Property(c => c.PrimaryType).HasMaxLength(20);
            entity.Property(c => c.Urgency).HasMaxLength(20);
            entity.HasIndex(c => new { c.WorkspaceId, c.State });
        });
    }
}
