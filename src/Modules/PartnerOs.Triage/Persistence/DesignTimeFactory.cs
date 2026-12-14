using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PartnerOs.Persistence;

namespace PartnerOs.Triage.Persistence;

/// <summary>Used by `dotnet ef migrations add` only; it never connects, so it needs no password.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<TriageDbContext>
{
    public TriageDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TriageDbContext>();
        options.UseModuleNpgsql("Host=localhost;Database=design_time", TriageDbContext.Schema);
        return new TriageDbContext(options.Options);
    }
}
