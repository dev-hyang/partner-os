using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PartnerOs.Persistence;

namespace PartnerOs.Scheduling.Persistence;

/// <summary>Used by `dotnet ef migrations add` only; it never connects, so it needs no password.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<SchedulingDbContext>
{
    public SchedulingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulingDbContext>();
        options.UseModuleNpgsql("Host=localhost;Database=design_time", SchedulingDbContext.Schema);
        return new SchedulingDbContext(options.Options);
    }
}
