using Microsoft.EntityFrameworkCore;
using PartnerOs.Persistence;
using PartnerOs.Persistence.Outbox;
using PartnerOs.Scheduling.Domain;

namespace PartnerOs.Scheduling.Persistence;

internal sealed class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : DbContext(options)
{
    public const string Schema = "scheduling";

    public DbSet<ScanSchedule> Schedules => Set<ScanSchedule>();

    public DbSet<ScheduleState> ScheduleStates => Set<ScheduleState>();

    public DbSet<ScanRun> Runs => Set<ScanRun>();

    public DbSet<ScanRunSource> RunSources => Set<ScanRunSource>();

    public DbSet<ScanRunEvent> RunEvents => Set<ScanRunEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SchedulingDbContext).Assembly);
    }
}
