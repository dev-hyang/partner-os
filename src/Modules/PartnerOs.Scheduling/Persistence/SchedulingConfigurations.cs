using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PartnerOs.Persistence;
using PartnerOs.Scheduling.Domain;

namespace PartnerOs.Scheduling.Persistence;

internal sealed class ScanScheduleConfiguration : IEntityTypeConfiguration<ScanSchedule>
{
    public void Configure(EntityTypeBuilder<ScanSchedule> entity)
    {
        entity.ToTable("scan_schedules");
        entity.HasKey(s => s.Id);
        entity.Property(s => s.Name).HasMaxLength(100);
        entity.Property(s => s.Cron).HasMaxLength(100);
        entity.Property(s => s.TimeZone).HasMaxLength(64);
        entity.Property(s => s.Sources).HasColumnType("text[]");
        entity.Property(s => s.UpdatedBy).HasMaxLength(200);
        entity.Property(s => s.Revision).IsConcurrencyToken();
        entity.HasIndex(s => new { s.WorkspaceId, s.Name }).IsUnique().HasFilter("deleted_at IS NULL");
        entity.HasQueryFilter(s => s.DeletedAt == null);
    }
}

internal sealed class ScheduleStateConfiguration : IEntityTypeConfiguration<ScheduleState>
{
    public void Configure(EntityTypeBuilder<ScheduleState> entity)
    {
        entity.ToTable("schedule_states");
        entity.HasKey(s => s.WorkspaceId);
        entity.Property(s => s.PausedBy).HasMaxLength(200);
    }
}

internal sealed class ScanRunConfiguration : IEntityTypeConfiguration<ScanRun>
{
    public void Configure(EntityTypeBuilder<ScanRun> entity)
    {
        entity.ToTable("scan_runs");
        entity.HasKey(r => r.Id);
        entity.Property(r => r.Trigger).HasMaxLength(100);
        entity.Property(r => r.Status).HasConversion(new SnakeCaseEnumConverter<ScanRunStatus>()).HasMaxLength(20);
        entity.Property(r => r.Reason).HasMaxLength(200);
        entity.Property(r => r.Sources).HasColumnType("text[]");
        entity.Property(r => r.CostUsd).HasPrecision(12, 6);
        entity.HasIndex(r => new { r.WorkspaceId, r.StartedAt });
        entity.HasIndex(r => r.RetryOf);
    }
}

internal sealed class ScanRunSourceConfiguration : IEntityTypeConfiguration<ScanRunSource>
{
    public void Configure(EntityTypeBuilder<ScanRunSource> entity)
    {
        entity.ToTable("scan_run_sources");
        entity.HasKey(s => new { s.RunId, s.Source });
        entity.Property(s => s.Source).HasMaxLength(40);
        entity.Property(s => s.CursorBefore).HasMaxLength(500);
        entity.Property(s => s.CursorAfter).HasMaxLength(500);
        entity.Property(s => s.Status).HasConversion(new SnakeCaseEnumConverter<ScanRunSourceStatus>()).HasMaxLength(20);
        entity.Property(s => s.Error).HasMaxLength(500);
        entity.HasOne<ScanRun>().WithMany().HasForeignKey(s => s.RunId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ScanRunEventConfiguration : IEntityTypeConfiguration<ScanRunEvent>
{
    public void Configure(EntityTypeBuilder<ScanRunEvent> entity)
    {
        entity.ToTable("scan_run_events");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).UseIdentityAlwaysColumn();
        entity.Property(e => e.Level).HasConversion(new SnakeCaseEnumConverter<RunEventLevel>()).HasMaxLength(10);
        entity.Property(e => e.Step).HasConversion(new SnakeCaseEnumConverter<RunStep>()).HasMaxLength(20);
        entity.Property(e => e.Source).HasMaxLength(40);
        entity.Property(e => e.Message).HasMaxLength(ScanRunEvent.MaxMessageLength);
        entity.Property(e => e.TraceId).HasMaxLength(64);
        entity.HasIndex(e => new { e.RunId, e.At });
        entity.HasOne<ScanRun>().WithMany().HasForeignKey(e => e.RunId).OnDelete(DeleteBehavior.Cascade);
    }
}
