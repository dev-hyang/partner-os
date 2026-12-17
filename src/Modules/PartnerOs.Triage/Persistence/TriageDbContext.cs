using Microsoft.EntityFrameworkCore;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Triage.Domain;

namespace PartnerOs.Triage.Persistence;

internal sealed class TriageDbContext(DbContextOptions<TriageDbContext> options) : DbContext(options)
{
    public const string Schema = "triage";

    public DbSet<Candidate> Candidates => Set<Candidate>();

    public DbSet<SignalClassification> Classifications => Set<SignalClassification>();

    public DbSet<Relation> Relations => Set<Relation>();

    public DbSet<Correction> Corrections => Set<Correction>();

    public DbSet<RedactionMapRecord> RedactionMap => Set<RedactionMapRecord>();

    public DbSet<SecretFingerprintRecord> SecretFingerprints => Set<SecretFingerprintRecord>();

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
            entity.Property(c => c.DismissReason).HasMaxLength(Candidate.MaxDismissReason);
            entity.Property(c => c.Version).IsRowVersion();
            entity.HasIndex(c => new { c.WorkspaceId, c.State });
            entity.HasIndex(c => new { c.WorkspaceId, c.UrgencyRank, c.UpdatedAt });
            entity.HasIndex(c => c.SignalIds).HasMethod("gin");
        });
        modelBuilder.Entity<Correction>(entity =>
        {
            entity.ToTable("corrections");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.SignalKey).HasMaxLength(200);
            entity.Property(c => c.Source).HasMaxLength(50);
            entity.Property(c => c.Field).HasMaxLength(20);
            entity.Property(c => c.ModelValue).HasMaxLength(200);
            entity.Property(c => c.CorrectedValue).HasMaxLength(200);
            entity.Property(c => c.CorrectedBy).HasMaxLength(200);
            entity.Property(c => c.Model).HasMaxLength(100);
            entity.Property(c => c.PromptVersion).HasMaxLength(50);
            entity.HasIndex(c => new { c.WorkspaceId, c.CorrectedAt });
            entity.HasIndex(c => c.CandidateId);
        });
        modelBuilder.Entity<SignalClassification>(entity =>
        {
            entity.ToTable("classifications");
            entity.HasKey(c => c.SignalId);
            entity.Property(c => c.Status).HasConversion(new SnakeCaseEnumConverter<TriageStatus>()).HasMaxLength(20);
            entity.Property(c => c.LastError).HasMaxLength(SignalClassification.MaxReason);
            entity.Property(c => c.Reason).HasMaxLength(SignalClassification.MaxReason);
            entity.Property(c => c.Model).HasMaxLength(100);
            entity.Property(c => c.SignalKey).HasMaxLength(200);
            entity.Property(c => c.Source).HasMaxLength(20);
            entity.Property(c => c.PromptVersion).HasMaxLength(40);
            entity.Property(c => c.Type).HasMaxLength(20);
            entity.Property(c => c.Urgency).HasMaxLength(20);
            entity.Property(c => c.Service).HasMaxLength(100);
            entity.Property(c => c.Summary).HasMaxLength(SignalClassification.MaxSummary);
            entity.Property(c => c.Injection).HasMaxLength(20);
            entity.Property(c => c.InjectionRules).HasMaxLength(SignalClassification.MaxRules);
            entity.Property(c => c.CostUsd).HasPrecision(12, 6);
            entity.HasIndex(c => new { c.WorkspaceId, c.Status, c.QueuedAt });
            entity.HasIndex(c => new { c.WorkspaceId, c.ClassifiedAt });
        });
        modelBuilder.Entity<Relation>(entity =>
        {
            entity.ToTable("relations");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.RelatedRef).HasMaxLength(Relation.MaxRef);
            entity.Property(r => r.Kind).HasConversion(new SnakeCaseEnumConverter<RelationKind>()).HasMaxLength(20);
            entity.Property(r => r.Evidence).HasMaxLength(Relation.MaxEvidence);
            entity.HasOne<Candidate>().WithMany().HasForeignKey(r => r.CandidateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(r => new { r.CandidateId, r.Kind, r.RelatedRef }).IsUnique();
            entity.HasIndex(r => r.WorkspaceId);
        });
        modelBuilder.Entity<RedactionMapRecord>(entity =>
        {
            entity.ToTable("redaction_map");
            entity.HasKey(r => new { r.WorkspaceId, r.Token });
            entity.Property(r => r.Token).HasMaxLength(40);
            entity.Property(r => r.Kind).HasMaxLength(20);
            entity.Property(r => r.Value).HasMaxLength(RedactionMapRecord.MaxValue);
        });
        modelBuilder.Entity<SecretFingerprintRecord>(entity =>
        {
            entity.ToTable("secret_fingerprints");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.SignalKey).HasMaxLength(200);
            entity.Property(r => r.Kind).HasMaxLength(40);
            entity.Property(r => r.Fingerprint).HasMaxLength(80);
            entity.HasIndex(r => new { r.WorkspaceId, r.SignalKey, r.Fingerprint }).IsUnique();
        });
    }
}
