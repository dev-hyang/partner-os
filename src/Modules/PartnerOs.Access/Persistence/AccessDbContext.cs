using Microsoft.EntityFrameworkCore;
using PartnerOs.Access.Domain;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;

namespace PartnerOs.Access.Persistence;

internal sealed class AccessDbContext(DbContextOptions<AccessDbContext> options) : DbContext(options)
{
    public const string Schema = "access";

    public DbSet<Member> Members => Set<Member>();

    public DbSet<SettingsVersion> SettingsVersions => Set<SettingsVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.Entity<Member>(entity =>
        {
            entity.HasKey(m => new { m.WorkspaceId, m.UserId });
            entity.Property(m => m.UserId).HasMaxLength(200);
            entity.Property(m => m.Role).HasConversion(new SnakeCaseEnumConverter<Role>()).HasMaxLength(20);
            entity.Property(m => m.InvitedBy).HasMaxLength(200);
            // Exactly one Owner per workspace (ADR-0010 §1).
            entity.HasIndex(m => m.WorkspaceId).IsUnique().HasFilter("role = 'owner'").HasDatabaseName("ux_members_one_owner");
        });
        modelBuilder.Entity<SettingsVersion>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Tab).HasMaxLength(40);
            entity.Property(s => s.ChangedBy).HasMaxLength(200);
            entity.Property(s => s.Diff).HasColumnType("jsonb");
            entity.Property(s => s.Snapshot).HasColumnType("jsonb");
            entity.HasIndex(s => new { s.WorkspaceId, s.Tab, s.Version }).IsUnique();
        });
    }

    /// <summary>The tab's current version, untracked; null when it was never saved.</summary>
    public Task<SettingsVersion?> LatestSettingsAsync(Guid workspaceId, string tab, CancellationToken cancellationToken) =>
        SettingsVersions.AsNoTracking().Where(s => s.WorkspaceId == workspaceId && s.Tab == tab)
            .OrderByDescending(s => s.Version).FirstOrDefaultAsync(cancellationToken);
}
