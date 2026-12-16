using Microsoft.EntityFrameworkCore;
using PartnerOs.Intake.Domain;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Intake.Persistence;

internal sealed class IntakeDbContext(DbContextOptions<IntakeDbContext> options) : DbContext(options)
{
    public const string Schema = "intake";

    public DbSet<Signal> Signals => Set<Signal>();

    public DbSet<SourceCursor> SourceCursors => Set<SourceCursor>();

    public DbSet<SignalEmbedding> SignalEmbeddings => Set<SignalEmbedding>();

    public DbSet<SignalMatchRecord> SignalMatches => Set<SignalMatchRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasPostgresExtension("vector");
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
            entity.Property(s => s.FilterReason).HasMaxLength(60);
            entity.Property(s => s.Untrusted).HasDefaultValue(true);
            entity.Property(s => s.Attributes)
                .HasColumnType("jsonb")
                .HasConversion(JsonColumnConverter.StringMap, JsonColumnConverter.StringMapComparer);
            entity.HasIndex(s => new { s.WorkspaceId, s.Source, s.SourceId, s.Version }).IsUnique();
            entity.HasIndex(s => s.Origin);
            // Signals stored before references existed get none; they still match by similarity.
            entity.Property(s => s.OwnReferences).HasDefaultValueSql("'{}'::text[]");
            entity.Property(s => s.MentionedReferences).HasDefaultValueSql("'{}'::text[]");
            entity.HasIndex(s => s.OwnReferences).HasMethod("gin");
            entity.HasIndex(s => s.MentionedReferences).HasMethod("gin");
            entity.Property(s => s.IdentifierTokens).HasDefaultValueSql("'{}'::text[]");
            entity.HasIndex(s => s.IdentifierTokens).HasMethod("gin");
        });
        modelBuilder.Entity<SourceCursor>(entity =>
        {
            entity.ToTable("source_cursors");
            entity.HasKey(c => new { c.WorkspaceId, c.Source });
            entity.Property(c => c.Source).HasMaxLength(40);
            entity.Property(c => c.Cursor).HasMaxLength(500);
        });
        modelBuilder.Entity<SignalEmbedding>(entity =>
        {
            entity.ToTable("signal_embeddings");
            entity.HasKey(e => e.SignalId);
            entity.Property(e => e.Model).HasMaxLength(SignalEmbedding.MaxModelLength);
            entity.Property(e => e.Embedding).HasColumnType($"vector({SignalEmbedding.Dimensions})");
            entity.HasOne<Signal>().WithOne().HasForeignKey<SignalEmbedding>(e => e.SignalId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.WorkspaceId, e.Model });
            entity.HasIndex(e => e.Embedding).HasMethod("hnsw").HasOperators("vector_cosine_ops");
        });
        modelBuilder.Entity<SignalMatchRecord>(entity =>
        {
            entity.ToTable("signal_matches");
            entity.HasKey(m => new { m.SignalId, m.MatchedSignalId });
            entity.Property(m => m.Kind).HasMaxLength(20);
            entity.Property(m => m.Evidence).HasMaxLength(SignalMatchRecord.MaxEvidenceLength);
            entity.HasOne<Signal>().WithMany().HasForeignKey(m => m.SignalId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(m => new { m.WorkspaceId, m.SignalId });
        });
    }
}
