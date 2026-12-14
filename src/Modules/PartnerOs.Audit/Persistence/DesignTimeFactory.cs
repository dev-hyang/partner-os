using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PartnerOs.Persistence;

namespace PartnerOs.Audit.Persistence;

/// <summary>Used by `dotnet ef migrations add` only; it never connects, so it needs no password.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>();
        options.UseModuleNpgsql("Host=localhost;Database=design_time", AuditDbContext.Schema);
        return new AuditDbContext(options.Options);
    }
}
